namespace CareerCoach.Web.Models;

public record InterviewRequest(string Message, string? Strategy = "balanced", string? Language = "en");
public record InterviewResponse(string Reply, int? InterviewScore, string? InterviewSummary);
