namespace CareerCoach.Web.Models;

public class InterviewMessage
{
    public int Id { get; set; }
    public int AnalysisSessionId { get; set; }
    public string Role { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
