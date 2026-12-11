using CareerCoach.Web.Data;
using Google.GenAI;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var apiKey = builder.Configuration["Gemini:ApiKey"]
    ?? throw new InvalidOperationException("Gemini:ApiKey bulunamadı!");

builder.Services.AddSingleton(_ => new Client(apiKey: apiKey));
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite("Data Source=careercoach.db"));

var app = builder.Build();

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

app.Run();