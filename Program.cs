using System.Text.Json;
using CareerCoach.Web.AI;
using CareerCoach.Web.Data;
using CareerCoach.Web.Models;
using Google.GenAI;
using Google.GenAI.Types;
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

app.MapGet("/api/test-ai", async (Client client, ILogger<Program> logger) =>
{
    try
    {
        var content = new Content
        {
            Role = "user",
            Parts = [new Part { Text = "Hello! You are a career coach, introduce yourself in one short sentence." }]
        };

        var response = await GeminiHelper.GenerateWithFallbackAsync(client, [content]);

        var text = response.Candidates?[0]?.Content?.Parts?[0]?.Text ?? "No response received.";
        return Results.Ok(new { message = text });
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Error in /api/test-ai");
        return Results.Json(new { error = ex.Message }, statusCode: 500);
    }
});

app.MapPost("/api/analyze", async (
    IFormFile cvFile,
    [FromForm] string jobDescription,
    [FromForm] string? language,
    CvAnalyzerService analyzer,
    AppDbContext db,
    ILogger<Program> logger) =>
{
    if (cvFile is null || cvFile.Length == 0)
        return Results.BadRequest(new { error = "Please upload a CV file." });

    if (string.IsNullOrWhiteSpace(jobDescription))
        return Results.BadRequest(new { error = "Please enter the job description." });

    string[] allowedTypes = ["application/pdf", "image/jpeg", "image/png", "image/webp"];
    if (!allowedTypes.Contains(cvFile.ContentType))
        return Results.BadRequest(new { error = "Only PDF, PNG, JPEG, or WEBP files are supported." });

    try
    {
        using var ms = new MemoryStream();
        await cvFile.CopyToAsync(ms);
        var cvBytes = ms.ToArray();

        var result = await analyzer.AnalyzeAsync(cvBytes, cvFile.ContentType, jobDescription, language);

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
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Error in /api/analyze");
        return Results.Json(new { error = ex.Message }, statusCode: 500);
    }
}).DisableAntiforgery();

app.MapGet("/api/sessions", async (string? q, AppDbContext db) =>
{
    var query = db.Sessions.AsNoTracking().AsQueryable();

    if (!string.IsNullOrWhiteSpace(q))
    {
        var term = q.Trim().ToLower();
        query = query.Where(s =>
            s.CandidateCvFileName.ToLower().Contains(term) ||
            s.JobDescription.ToLower().Contains(term));
    }

    var sessions = await query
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

app.MapDelete("/api/sessions/{id:int}", async (int id, AppDbContext db) =>
{
    var session = await db.Sessions
        .Include(s => s.Messages)
        .FirstOrDefaultAsync(s => s.Id == id);

    if (session is null)
        return Results.NotFound(new { error = "Session not found." });

    db.Sessions.Remove(session);
    await db.SaveChangesAsync();

    return Results.NoContent();
});

app.MapPost("/api/sessions/{id:int}/interview", async (
    int id,
    InterviewRequest request,
    InterviewAgentService agent,
    ILogger<Program> logger) =>
{
    if (string.IsNullOrWhiteSpace(request.Message))
        return Results.BadRequest(new { error = "Message cannot be empty." });

    try
    {
        var result = await agent.ChatAsync(id, request.Message, request.Strategy, request.Language);
        return result is null
            ? Results.NotFound(new { error = "Session not found." })
            : Results.Ok(result);
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Error in /api/sessions/{SessionId}/interview", id);
        return Results.Json(new { error = ex.Message }, statusCode: 500);
    }
});

app.Run();
