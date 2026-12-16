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
        string jobDescription)
    {
        var schema = new Schema
        {
            Type = GeminiType.Object,
            Properties = new Dictionary<string, Schema>
            {
                ["matchScore"] = new Schema { Type = GeminiType.Integer, Description = "0 ile 100 arası uyum puanı" },
                ["summary"] = new Schema { Type = GeminiType.String, Description = "Kısa genel değerlendirme" },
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
                 new Part { Text = $"Hedef İş İlanı:\n{jobDescription}\n\nEkteki CV'yi bu ilana göre analiz et." }
            ]
        };

        var config = new GenerateContentConfig
        {
            SystemInstruction = new Content
            {
                Parts = [new Part { Text = "Sen deneyimli bir teknik işe alım uzmanı ve kariyer koçusun. Adayın CV'sini verilen iş ilanıyla objektif kıyasla ve Türkçe yanıt üret." }]
            },
            Temperature = 0.2,
            ResponseMimeType = "application/json",
            ResponseSchema = schema
        };

        var response = await client.Models.GenerateContentAsync(
           model: "gemini-3.8-flash",
           contents: userContent,
           config: config
           );
        var json = response.Candidates?[0]?.Content?.Parts?[0]?.Text
           ?? throw new InvalidOperationException("Gemini boş yanıt döndürdü.");

        return JsonSerializer.Deserialize<CvAnalysisResult>(json, JsonOptions)
            ?? throw new InvalidOperationException("Analiz JSON'ı çözümlenemedi.");
    }
}
