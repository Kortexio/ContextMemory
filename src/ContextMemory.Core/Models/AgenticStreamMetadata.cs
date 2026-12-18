using System.Text.Json.Serialization;
using ContextMemory.Core.Agentic;
using ContextMemory.Core.Localization;

namespace ContextMemory.Core.Models;

public record AgenticStreamMetadata
{
    [JsonPropertyName("phase")]
    public string Phase { get; init; } = string.Empty;

    [JsonPropertyName("iteration")]
    public int? Iteration { get; init; }

    [JsonPropertyName("tool_name")]
    public string? ToolName { get; init; }

    [JsonPropertyName("detail")]
    public string? Detail { get; init; }

    [JsonPropertyName("artifact_id")]
    public string? ArtifactId { get; init; }

    [JsonPropertyName("label")]
    public string? Label { get; init; }

    [JsonPropertyName("steps")]
    public IReadOnlyList<AgenticStepSummary>? Steps { get; init; }

    [JsonPropertyName("iterations")]
    public int? Iterations { get; init; }

    [JsonPropertyName("timed_out")]
    public bool? TimedOut { get; init; }

    [JsonPropertyName("max_iterations_reached")]
    public bool? MaxIterationsReached { get; init; }

    [JsonPropertyName("awaiting_confirmation")]
    public bool? AwaitingConfirmation { get; init; }

    [JsonPropertyName("pending_confirmation_id")]
    public string? PendingConfirmationId { get; init; }

    [JsonPropertyName("awaiting_input")]
    public bool? AwaitingInput { get; init; }

    [JsonPropertyName("pending_input_id")]
    public string? PendingInputId { get; init; }

    public static AgenticStreamMetadata FromProgress(AgenticProgressEvent evt, string? defaultLanguage = null) =>
        new()
        {
            Phase = evt.Phase.ToString(),
            Iteration = evt.Iteration,
            ToolName = evt.ToolName,
            Detail = evt.Detail,
            ArtifactId = evt.ArtifactId,
            Label = AgenticProgressFormatter.FormatEvent(evt, defaultLanguage)
        };

    public static AgenticStreamMetadata FromResult(AgentResult result, string? defaultLanguage = null)
    {
        // Budget/duplicate rejections are harness control signals, not tool executions.
        // Keep them in the internal run log, but do not present them as failed tools to users.
        var visibleSteps = result.Steps
            .Where(s => !AgenticDuplicateToolCallGuard.IsHarnessPolicyRejection(s))
            .ToList();

        if (result.AwaitingInput)
        {
            return new AgenticStreamMetadata
            {
                Phase = "AwaitingInput",
                Iterations = result.Iterations,
                ToolName = "ask_user",
                AwaitingInput = true,
                PendingInputId = result.PendingInputId,
                Detail = result.FinalAnswer,
                Label = result.FinalAnswer,
                Steps = visibleSteps.Select(s => AgenticStepSummary.FromStep(s, defaultLanguage)).ToList()
            };
        }

        if (result.AwaitingConfirmation)
        {
            return new AgenticStreamMetadata
            {
                Phase = AgenticProgressPhase.AwaitingConfirmation.ToString(),
                Iterations = result.Iterations,
                AwaitingConfirmation = true,
                PendingConfirmationId = result.PendingConfirmationId,
                Detail = result.FinalAnswer,
                Label = result.PendingKind == AgenticPendingKinds.MaxIterations
                    ? AgenticProgressFormatter.FormatEvent(new AgenticProgressEvent
                    {
                        Phase = AgenticProgressPhase.AwaitingConfirmation,
                        Detail = AgenticMessages.ProgressHumanReviewAfterMaxIterations(defaultLanguage)
                    }, defaultLanguage)
                    : AgenticProgressFormatter.FormatEvent(new AgenticProgressEvent
                    {
                        Phase = AgenticProgressPhase.AwaitingConfirmation,
                        Detail = AgenticMessages.ProgressDestructiveBlocked(defaultLanguage)
                    }, defaultLanguage),
                Steps = visibleSteps.Select(s => AgenticStepSummary.FromStep(s, defaultLanguage)).ToList()
            };
        }

        return new AgenticStreamMetadata
        {
            Phase = AgenticProgressPhase.Completed.ToString(),
            Iterations = result.Iterations,
            TimedOut = result.TimedOut ? true : null,
            MaxIterationsReached = result.MaxIterationsReached ? true : null,
            Detail = result.TimedOut
                ? AgenticMessages.ProgressTimedOutDetail(defaultLanguage)
                : result.MaxIterationsReached
                    ? AgenticMessages.ProgressMaxIterationsDetail(defaultLanguage)
                    : AgenticMessages.ProgressCompletedDetail(defaultLanguage),
            Label = result.TimedOut
                ? AgenticProgressFormatter.FormatEvent(new AgenticProgressEvent
                {
                    Phase = AgenticProgressPhase.TimedOut,
                    Detail = AgenticMessages.ProgressTimedOutWithStats(result.Iterations, defaultLanguage)
                }, defaultLanguage)
                : AgenticProgressFormatter.FormatEvent(new AgenticProgressEvent
                {
                    Phase = AgenticProgressPhase.Completed,
                    Detail = AgenticMessages.ProgressCompletedWithStats(
                        result.Iterations,
                        visibleSteps.Count,
                        defaultLanguage)
                }, defaultLanguage),
            Steps = visibleSteps.Select(s => AgenticStepSummary.FromStep(s, defaultLanguage)).ToList()
        };
    }
}

public record AgenticStepSummary
{
    [JsonPropertyName("iteration")]
    public int Iteration { get; init; }

    [JsonPropertyName("tool_name")]
    public string ToolName { get; init; } = string.Empty;

    [JsonPropertyName("success")]
    public bool Success { get; init; }

    [JsonPropertyName("exit_code")]
    public int? ExitCode { get; init; }

    [JsonPropertyName("duration_ms")]
    public double DurationMs { get; init; }

    [JsonPropertyName("label")]
    public string Label { get; init; } = string.Empty;

    [JsonPropertyName("summary")]
    public string? Summary { get; init; }

    [JsonPropertyName("entities")]
    public Dictionary<string, string>? Entities { get; init; }

    public static AgenticStepSummary FromStep(AgentExecutionStep step, string? defaultLanguage = null)
    {
        var summary = step.Summary;
        if (string.IsNullOrWhiteSpace(summary)
            && (string.Equals(step.ToolName, "todo_write", StringComparison.OrdinalIgnoreCase)
                || string.Equals(step.ToolName, "canvas_write", StringComparison.OrdinalIgnoreCase))
            && !string.IsNullOrWhiteSpace(step.Output))
        {
            var max = string.Equals(step.ToolName, "canvas_write", StringComparison.OrdinalIgnoreCase) ? 20_000 : 400;
            summary = step.Output.Length > max ? step.Output[..max] + "…" : step.Output;
        }

        return new()
        {
            Iteration = step.Iteration,
            ToolName = step.ToolName,
            Success = step.Success,
            ExitCode = step.ExitCode,
            DurationMs = step.Duration.TotalMilliseconds,
            Label = AgenticProgressFormatter.FormatToolCompleted(step, defaultLanguage),
            Summary = summary,
            Entities = step.Entities
        };
    }
}
