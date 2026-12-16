# CareerCoach — AI Career Coach & Interview Simulator

A multi-agent, multimodal AI career coaching and mock interview web application built with **ASP.NET Core Minimal API**, **Entity Framework Core (SQLite)**, and the official **Google Gemini (`Google.GenAI`) .NET SDK**.

## Screenshots

### Analysis Report
![Analysis Report](docs/screenshots/analysis-report.png)

### Live Interview Room (Tool Calling)
![Interview Room](docs/screenshots/interview-room.png)

## Features

- **Multimodal CV Analysis (`CvAnalyzerService`):** Sends PDF, PNG, JPEG, or WEBP resumes directly as inline binary blobs (`InlineData`) to Gemini and compares them against a target job description.
- **Structured Output (`ResponseSchema`):** Enforces a deterministic JSON schema returning `MatchScore`, `Summary`, `Strengths`, `MissingSkills`, and `InterviewFocusTopics`.
- **Multi-Agent Pipeline:** Passes the analysis report and identified skill gaps from Agent 1 into Agent 2 (`InterviewAgentService`) as contextual system instructions.
- **Function / Tool Calling (`save_interview_result`):** Allows the interviewer agent to invoke a C# tool when the interview concludes, persisting a 0–100 interview score and performance summary in SQLite.
- **Model Fallback (`GeminiHelper`):** Uses `gemini-3.5-flash-lite` with automatic fallback to `gemini-3.6-flash` and `gemini-3.8-flash` on transient overload or timeout.
- **Persistent Sessions & Chat History (EF Core + SQLite):** Stores analysis sessions and multi-turn interview messages in `careercoach.db`.
- **Sidebar + Tabs Web UI (`wwwroot/index.html`):** Clean studio interface with drag-and-drop CV upload, session history sidebar, visual match score ring, and live interview chat.

## Tech Stack

- **.NET 11** (ASP.NET Core Minimal API + Static Files)
- **Google.GenAI** (`2.5.0`) — `gemini-3.5-flash-lite` / `gemini-3.6-flash` / `gemini-3.8-flash`
- **Entity Framework Core + SQLite** (`Microsoft.EntityFrameworkCore.Sqlite`)
- **Vanilla HTML / CSS / JavaScript** (`fetch` API)

## Project Structure

```text
CareerCoach.Web/
├── AI/
│   ├── CvAnalyzerService.cs        # Agent 1: Multimodal CV & job analysis (ResponseSchema)
│   ├── GeminiHelper.cs             # Model fallback & timeout handling
│   └── InterviewAgentService.cs    # Agent 2: Contextual interviewer & Tool Calling loop
├── Data/
│   └── AppDbContext.cs             # EF Core SQLite DbContext
├── docs/
│   └── screenshots/                # README screenshots
├── Models/
│   ├── AnalysisSession.cs          # Analysis session database entity
│   ├── CvAnalysisResult.cs         # Structured analysis JSON DTO
│   ├── InterviewDtos.cs            # Interview request/response DTOs
│   └── InterviewMessage.cs         # Chat message database entity
├── wwwroot/
│   └── index.html                  # Sidebar + Tabs web UI
└── Program.cs                      # DI setup, DB initialization, and Minimal API endpoints
```

## Getting Started

1. Clone the repository and navigate into the project directory:
   ```bash
   git clone https://github.com/beriltzcn/CareerCoach.git
   cd CareerCoach
   ```

2. Configure your Gemini API key using **User Secrets**:
   ```bash
   dotnet user-secrets set "Gemini:ApiKey" "YOUR_GEMINI_API_KEY"
   ```

3. Run the application:
   ```bash
   dotnet run
   ```

4. Open the `http://localhost:XXXX` URL printed in the terminal. *(SQLite creates `careercoach.db` automatically on first run.)*

## API Endpoints

| Method | Route | Description |
| --- | --- | --- |
| `GET` | `/api/test-ai` | Quick Gemini API connectivity check |
| `POST` | `/api/analyze` | Analyzes uploaded CV (`multipart/form-data`) against a job description |
| `GET` | `/api/sessions` | Lists saved analysis sessions |
| `GET` | `/api/sessions/{id}` | Returns full analysis report and message history for a session |
| `POST` | `/api/sessions/{id}/interview` | Sends an interview turn and executes Tool Calling when completed |
