using System.Text.Json;
using CareerCoach.Web.Models;
using Google.GenAI;
using Google.GenAI.Types;
using GeminiType = Google.GenAI.Types.Type;

namespace CareerCoach.Web.AI;

public class CvAnalyzerService(Client client)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public async Task<CvAnalysisResult> AnalyzeAsync(
        byte[] cvBytes,
        string cvMimeType,
        string jobDescription,
        string? language = "en")
    {
        var isTurkish = string.Equals(language, "tr", StringComparison.OrdinalIgnoreCase);
        var targetLanguage = isTurkish ? "Turkish" : "English";

        var schema = new Schema
        {
            Type = GeminiType.Object,
            Properties = new Dictionary<string, Schema>
            {
                ["matchScore"] = new Schema { Type = GeminiType.Integer, Description = "Match score between 0 and 100" },
                ["summary"] = new Schema { Type = GeminiType.String, Description = "Short overall evaluation" },
                ["strengths"] = new Schema
                {
                    Type = GeminiType.Array,
                    Items = new Schema { Type = GeminiType.String }
                },
                ["missingSkills"] = new Schema
                {
                    Type = GeminiType.Array,
                    Items = new Schema { Type = GeminiType.String }
                },
                ["interviewFocusTopics"] = new Schema
                {
                    Type = GeminiType.Array,
                    Items = new Schema { Type = GeminiType.String }
                }
            },

            Required = ["matchScore", "summary", "strengths", "missingSkills", "interviewFocusTopics"]
        };

        var userContent = new Content
        {
            Role = "user",
            Parts =
            [
                 new Part { InlineData = new Blob { Data = cvBytes, MimeType = cvMimeType } },
                 new Part { Text = $"Target Job Description:\n{jobDescription}\n\nAnalyze the attached CV against this job description." }
            ]
        };

        var config = new GenerateContentConfig
        {
            SystemInstruction = new Content
            {
                Parts = [new Part { Text = $"You are an experienced technical recruiter and career coach. Objectively compare the candidate's CV against the provided job description and write all JSON text fields in {targetLanguage}." }]
            },
            ResponseMimeType = "application/json",
            ResponseSchema = schema
        };

        var response = await GeminiHelper.GenerateWithFallbackAsync(
            client,
            [userContent],
            config
        );
        var json = response.Candidates?[0]?.Content?.Parts?[0]?.Text
           ?? throw new InvalidOperationException("Gemini returned an empty response.");

        return JsonSerializer.Deserialize<CvAnalysisResult>(json, JsonOptions)
            ?? throw new InvalidOperationException("Failed to deserialize analysis JSON.");
    }
}
