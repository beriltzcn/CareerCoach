namespace CareerCoach.Web.Models;

public class AnalysisSession
{
    public int Id { get; set; }
    public string CandidateCvFileName { get; set; } = string.Empty;
    public string JobDescription { get; set; } = string.Empty;
    public int MatchScore { get; set; }
    public string AnalysisJson { get; set; } = string.Empty;
    public int? InterviewScore { get; set; }
    public string? InterviewSummary { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<InterviewMessage> Messages { get; set; } = [];
}
