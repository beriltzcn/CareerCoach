using CareerCoach.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace CareerCoach.Web.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<AnalysisSession> Sessions => Set<AnalysisSession>();
    public DbSet<InterviewMessage> Messages => Set<InterviewMessage>();
}
