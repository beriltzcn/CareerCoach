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
    public async Task<InterviewResponse?> ChatAsync(int sessionId, string userMessage)
    {
        var session = await db.Sessions
            .Include(s => s.Messages.OrderBy(m => m.CreatedAt))
            .FirstOrDefaultAsync(s => s.Id == sessionId);

        if (session is null)
            return null;

        var analysis = JsonSerializer.Deserialize<CvAnalysisResult>(session.AnalysisJson);

        var systemPrompt = $"""
            Sen teknik bir işe alım mülakatçısısın. Adayla Türkçe mülakat yapıyorsun.
            Adayın CV uyum puanı: {session.MatchScore}/100.
            Eksik becerileri: {string.Join(", ", analysis?.MissingSkills ?? [])}.
            Odaklanman gereken konular: {string.Join(", ", analysis?.InterviewFocusTopics ?? [])}.
            İş ilanı özeti: {session.JobDescription}

            Kurallar:
            - Her turda tek bir net mülakat sorusu sor ve adayın önceki cevabına kısa geri bildirim ver.
            - Aday "mülakatı bitir" dediğinde veya 4-5 soruluk verimli bir değerlendirme tamamlandığında mutlaka `save_interview_result` fonksiyonunu çağırarak 0-100 arası puanı ve kısa özeti kaydet.
            """;

        var saveResultTool = new Tool
        {
            FunctionDeclarations =
            [
                new FunctionDeclaration
                {
                    Name = "save_interview_result",
                    Description = "Mülakat tamamlandığında adayın mülakat puanını ve özet değerlendirmesini veritabanına kaydeder.",
                    Parameters = new Schema
                    {
                        Type = GeminiType.Object,
                        Properties = new Dictionary<string, Schema>
                        {
                            ["score"] = new Schema { Type = GeminiType.Integer, Description = "0 ile 100 arası mülakat puanı" },
                            ["summary"] = new Schema { Type = GeminiType.String, Description = "Adayın performansı hakkında kısa Türkçe özet" }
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
            Tools = [saveResultTool],
            Temperature = 0.6
        };

        string finalReply = "Yanıt üretilemedi.";

        for (int step = 0; step < 3; step++)
        {
            var response = await client.Models.GenerateContentAsync(
                model: "gemini-3.8-flash",
                contents: history,
                config: config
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
            return "Bilinmeyen veya parametresiz araç çağrısı.";

        var score = call.Args.TryGetValue("score", out var scoreObj)
            ? (scoreObj is JsonElement scoreEl ? scoreEl.GetInt32() : Convert.ToInt32(scoreObj))
            : 0;

        var summary = call.Args.TryGetValue("summary", out var sumObj)
            ? (sumObj is JsonElement sumEl ? sumEl.GetString() : sumObj?.ToString()) ?? string.Empty
            : string.Empty;

        session.InterviewScore = Math.Clamp(score, 0, 100);
        session.InterviewSummary = summary;

        return $"Mülakat sonucu başarıyla kaydedildi. Puan: {session.InterviewScore}";
    }
}