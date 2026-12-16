using System.Text.Json;
using CareerCoach.Web.AI;
using CareerCoach.Web.Data;
using CareerCoach.Web.Models;
using Google.GenAI;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var apiKey = builder.Configuration["Gemini:ApiKey"]
    ?? throw new InvalidOperationException("Gemini:ApiKey was not found!");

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
        contents: "Hello! You are a career coach, introduce yourself in one short sentence."
    );

    var text = response.Candidates?[0]?.Content?.Parts?[0]?.Text ?? "No response received.";
    return Results.Ok(new { message = text });
});

app.MapPost("/api/analyze", async (
    IFormFile cvFile,
    [FromForm] string jobDescription,
    CvAnalyzerService analyzer,
    AppDbContext db) =>
{
    if (cvFile is null || cvFile.Length == 0)
        return Results.BadRequest(new { error = "Please upload a CV file." });

    if (string.IsNullOrWhiteSpace(jobDescription))
        return Results.BadRequest(new { error = "Please enter the job description." });

    string[] allowedTypes = ["application/pdf", "image/jpeg", "image/png", "image/webp"];
    if (!allowedTypes.Contains(cvFile.ContentType))
        return Results.BadRequest(new { error = "Only PDF, PNG, JPEG, or WEBP files are supported." });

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
        return Results.NotFound(new { error = "Session not found." });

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
        return Results.BadRequest(new { error = "Message cannot be empty." });

    var result = await agent.ChatAsync(id, request.Message);
    return result is null
        ? Results.NotFound(new { error = "Session not found." })
        : Results.Ok(result);
});

app.Run();
