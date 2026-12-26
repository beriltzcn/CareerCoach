using System.Text.Json;
using CareerCoach.Web.Data;
using CareerCoach.Web.Models;
using Google.GenAI;
using Google.GenAI.Types;
using Microsoft.EntityFrameworkCore;
using GeminiType = Google.GenAI.Types.Type;

namespace CareerCoach.Web.AI;

public class InterviewAgentService(Client client, AppDbContext db)
{
    public async Task<InterviewResponse?> ChatAsync(
        int sessionId,
        string userMessage,
        string? strategy = "balanced",
        string? language = "en")
    {
        var session = await db.Sessions
            .Include(s => s.Messages.OrderBy(m => m.CreatedAt))
            .FirstOrDefaultAsync(s => s.Id == sessionId);

        if (session is null)
            return null;

        var analysis = JsonSerializer.Deserialize<CvAnalysisResult>(session.AnalysisJson);

        var strategyRule = (strategy ?? "balanced").ToLowerInvariant() switch
        {
            "gap-focused" => "Prioritize Missing skills heavily. Challenge the candidate on their skill gaps before asking general questions.",
            "deep-dive" => "Focus on the candidate's Strengths and ask senior-level architecture, trade-off, and debugging questions.",
            _ => "Start with 1-2 questions from Topics to focus on, then probe Missing skills in a balanced way."
        };

        var isTurkish = string.Equals(language, "tr", StringComparison.OrdinalIgnoreCase);
        var targetLanguage = isTurkish ? "Turkish" : "English";

        var systemPrompt = $"""
            You are a technical hiring interviewer conducting an interview in {targetLanguage}.
            Candidate CV match score: {session.MatchScore}/100.
            Strengths: {string.Join(", ", analysis?.Strengths ?? [])}.
            Missing skills: {string.Join(", ", analysis?.MissingSkills ?? [])}.
            Topics to focus on: {string.Join(", ", analysis?.InterviewFocusTopics ?? [])}.
            Job description summary: {session.JobDescription}
            Interview strategy: {strategyRule}

            Rules:
            - Conduct the entire interview and feedback strictly in {targetLanguage}.
            - Ask one clear interview question per turn and give brief feedback on the candidate's previous answer.
            - Follow the Interview strategy above when choosing the next question.
            - When the candidate asks to finish the interview or after 4-5 meaningful questions are completed, call the `save_interview_result` function to store a 0-100 score and a short summary in {targetLanguage}.
            """;

        var saveResultTool = new Tool
        {
            FunctionDeclarations =
            [
                new FunctionDeclaration
                {
                    Name = "save_interview_result",
                    Description = "Saves the candidate's interview score and summary evaluation to the database once the interview finishes.",
                    Parameters = new Schema
                    {
                        Type = GeminiType.Object,
                        Properties = new Dictionary<string, Schema>
                        {
                            ["score"] = new Schema { Type = GeminiType.Integer, Description = "Interview score between 0 and 100" },
                            ["summary"] = new Schema { Type = GeminiType.String, Description = $"Short {targetLanguage} summary of the candidate's performance" }
                        },
                        Required = ["score", "summary"]
                    }
                }
            ]
        };

        var history = session.Messages
            .Select(m => new Content
            {
                Role = m.Role,
                Parts = [new Part { Text = m.Content }]
            })
            .ToList();

        history.Add(new Content
        {
            Role = "user",
            Parts = [new Part { Text = userMessage }]
        });

        var config = new GenerateContentConfig
        {
            SystemInstruction = new Content { Parts = [new Part { Text = systemPrompt }] },
            Tools = [saveResultTool]
        };

        string finalReply = "Unable to generate a response.";

        for (int step = 0; step < 3; step++)
        {
            var response = await GeminiHelper.GenerateWithFallbackAsync(
                client,
                history,
                config
            );

            var modelContent = response.Candidates?[0]?.Content;
            if (modelContent?.Parts is null || modelContent.Parts.Count == 0)
                break;

            var functionCalls = modelContent.Parts
                .Where(p => p.FunctionCall is not null)
                .Select(p => p.FunctionCall!)
                .ToList();

            if (functionCalls.Count == 0)
            {
                finalReply = string.Join("\n", modelContent.Parts
                    .Where(p => !string.IsNullOrWhiteSpace(p.Text))
                    .Select(p => p.Text));
                break;
            }

            history.Add(modelContent);

            var toolResponseParts = new List<Part>();
            foreach (var call in functionCalls)
            {
                string outputMessage = ExecuteTool(call, session);
                toolResponseParts.Add(new Part
                {
                    FunctionResponse = new FunctionResponse
                    {
                        Id = call.Id,
                        Name = call.Name,
                        Response = new Dictionary<string, object> { ["output"] = outputMessage }
                    }
                });
            }

            history.Add(new Content { Role = "user", Parts = toolResponseParts });
        }

        db.Messages.Add(new InterviewMessage { AnalysisSessionId = session.Id, Role = "user", Content = userMessage });
        db.Messages.Add(new InterviewMessage { AnalysisSessionId = session.Id, Role = "model", Content = finalReply });
        await db.SaveChangesAsync();

        return new InterviewResponse(finalReply, session.InterviewScore, session.InterviewSummary);
    }

    private static string ExecuteTool(FunctionCall call, AnalysisSession session)
    {
        if (call.Name != "save_interview_result" || call.Args is null)
            return "Unknown tool or missing arguments.";

        var score = call.Args.TryGetValue("score", out var scoreObj)
            ? (scoreObj is JsonElement scoreEl ? scoreEl.GetInt32() : Convert.ToInt32(scoreObj))
            : 0;

        var summary = call.Args.TryGetValue("summary", out var sumObj)
            ? (sumObj is JsonElement sumEl ? sumEl.GetString() : sumObj?.ToString()) ?? string.Empty
            : string.Empty;

        session.InterviewScore = Math.Clamp(score, 0, 100);
        session.InterviewSummary = summary;

        return $"Interview result saved successfully. Score: {session.InterviewScore}";
    }
}