using CareerCoach.Web.Data;
using Google.GenAI;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using CareerCoach.Web.AI;
using CareerCoach.Web.Models;
using Microsoft.AspNetCore.Mvc;

var builder = WebApplication.CreateBuilder(args);

var apiKey = builder.Configuration["Gemini:ApiKey"]
    ?? throw new InvalidOperationException("Gemini:ApiKey bulunamadı!");

builder.Services.AddSingleton(_ => new Client(apiKey: apiKey));
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite("Data Source=careercoach.db"));
builder.Services.AddScoped<CvAnalyzerService>();
builder.Services.AddScoped<InterviewAgentService>();

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.EnsureCreated();
}

app.MapGet("/api/test-ai", async (Client client) =>
{
    var response = await client.Models.GenerateContentAsync(
        model: "gemini-3.8-flash",
        contents: "Merhaba! Sen bir kariyer koçusun, kendini 1 kısa cümleyle tanıt."
    );

    var text = response.Candidates?[0]?.Content?.Parts?[0]?.Text ?? "Yanıt alınamadı.";
    return Results.Ok(new { message = text });
});

app.MapPost("/api/analyze", async (
    IFormFile cvFile,
    [FromForm] string jobDescription,
    CvAnalyzerService analyzer,
    AppDbContext db) =>
{
    if (cvFile is null || cvFile.Length == 0)
        return Results.BadRequest(new { error = "Lütfen bir CV dosyası yükleyin." });

    if (string.IsNullOrWhiteSpace(jobDescription))
        return Results.BadRequest(new { error = "Lütfen iş ilanı metnini girin." });

    string[] allowedTypes = ["application/pdf", "image/jpeg", "image/png", "image/webp"];
    if (!allowedTypes.Contains(cvFile.ContentType))
        return Results.BadRequest(new { error = "Sadece PDF, PNG, JPEG veya WEBP dosyası desteklenir." });

    using var ms = new MemoryStream();
    await cvFile.CopyToAsync(ms);
    var cvBytes = ms.ToArray();

    var result = await analyzer.AnalyzeAsync(cvBytes, cvFile.ContentType, jobDescription);

    var session = new AnalysisSession
    {
        CandidateCvFileName = cvFile.FileName,
        JobDescription = jobDescription,
        MatchScore = result.MatchScore,
        AnalysisJson = JsonSerializer.Serialize(result)
    };

    db.Sessions.Add(session);
    await db.SaveChangesAsync();

    return Results.Ok(new { sessionId = session.Id, analysis = result });
}).DisableAntiforgery();

app.MapGet("/api/sessions", async (AppDbContext db) =>
{
    var sessions = await db.Sessions
        .OrderByDescending(s => s.CreatedAt)
        .Select(s => new
        {
            s.Id,
            s.CandidateCvFileName,
            s.MatchScore,
            s.InterviewScore,
            s.CreatedAt
        })
        .ToListAsync();

    return Results.Ok(sessions);
});

app.MapGet("/api/sessions/{id:int}", async (int id, AppDbContext db) =>
{
    var session = await db.Sessions
        .Include(s => s.Messages.OrderBy(m => m.CreatedAt))
        .FirstOrDefaultAsync(s => s.Id == id);

    if (session is null)
        return Results.NotFound(new { error = "Oturum bulunamadı." });

    var analysis = JsonSerializer.Deserialize<CvAnalysisResult>(session.AnalysisJson);

    return Results.Ok(new
    {
        session.Id,
        session.CandidateCvFileName,
        session.JobDescription,
        session.MatchScore,
        session.InterviewScore,
        session.InterviewSummary,
        session.CreatedAt,
        analysis,
        messages = session.Messages
    });

});

app.MapPost("/api/sessions/{id:int}/interview", async (
    int id,
    InterviewRequest request,
    InterviewAgentService agent) =>
{
    if (string.IsNullOrWhiteSpace(request.Message))
        return Results.BadRequest(new { error = "Mesaj boş olamaz." });

    var result = await agent.ChatAsync(id, request.Message);
    return result is null
        ? Results.NotFound(new { error = "Oturum bulunamadı." })
        : Results.Ok(result);
});

app.Run();