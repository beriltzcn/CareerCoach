namespace CareerCoach.Web.Models;

public record InterviewRequest(string Message);
public record InterviewResponse(string Reply, int? InterviewScore, string? InterviewSummary);
