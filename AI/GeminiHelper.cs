using Google.GenAI;
using Google.GenAI.Types;

namespace CareerCoach.Web.AI;

/// <summary>
/// Calls Gemini models with automatic fallback and remembers the fastest healthy model.
/// </summary>
public static class GeminiHelper
{
    private static readonly string[] Models =
    [
        "gemini-3.5-flash-lite",
        "gemini-3.6-flash",
        "gemini-3.8-flash"
    ];

    private static int _preferredIndex;

    public static async Task<GenerateContentResponse> GenerateWithFallbackAsync(
        Client client,
        List<Content> contents,
        GenerateContentConfig? config = null,
        CancellationToken ct = default)
    {
        Exception? lastError = null;
        int start = Volatile.Read(ref _preferredIndex);

        for (int offset = 0; offset < Models.Length; offset++)
        {
            int index = (start + offset) % Models.Length;
            string model = Models[index];

            using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            attemptCts.CancelAfter(TimeSpan.FromSeconds(15));

            try
            {
                var response = await client.Models.GenerateContentAsync(
                    model: model,
                    contents: contents,
                    config: config,
                    cancellationToken: attemptCts.Token
                );

                Volatile.Write(ref _preferredIndex, index);
                return response;
            }
            catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
            {
                lastError = new TimeoutException($"Model '{model}' timed out.", ex);
            }
            catch (Exception ex) when (IsTransientOrUnavailable(ex))
            {
                lastError = ex;
            }
        }

        throw lastError ?? new InvalidOperationException("All Gemini models failed.");
    }

    private static bool IsTransientOrUnavailable(Exception ex)
    {
        var msg = ex.Message;
        return msg.Contains("high demand", StringComparison.OrdinalIgnoreCase)
            || msg.Contains("unavailable", StringComparison.OrdinalIgnoreCase)
            || msg.Contains("no longer available", StringComparison.OrdinalIgnoreCase)
            || msg.Contains("overloaded", StringComparison.OrdinalIgnoreCase)
            || msg.Contains("not found", StringComparison.OrdinalIgnoreCase)
            || msg.Contains("503", StringComparison.OrdinalIgnoreCase)
            || msg.Contains("429", StringComparison.OrdinalIgnoreCase);
    }
}
