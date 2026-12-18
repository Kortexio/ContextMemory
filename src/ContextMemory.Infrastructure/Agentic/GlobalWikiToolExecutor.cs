using System.Text.Json;
using ContextMemory.Core.Agentic;
using ContextMemory.Core.Contracts;
using ContextMemory.Core.GlobalWiki;
using ContextMemory.Core.Models;

namespace ContextMemory.Infrastructure.Agentic;

public sealed class GlobalWikiToolExecutor : IToolExecutor, IToolDescriptor
{
    private readonly GlobalWikiService _wikiService;
    private readonly IGlobalWikiStore _wikiStore;

    public GlobalWikiToolExecutor(GlobalWikiService wikiService, IGlobalWikiStore wikiStore)
    {
        _wikiService = wikiService;
        _wikiStore = wikiStore;
    }

    public IEnumerable<ToolRegistration> Describe() =>
    [
        new(AgenticToolRegistry.WikiSearchToolName, ToolCapabilities.QueryFocused, ToolHandlerKind.AppScoped),
        new(AgenticToolRegistry.WikiGrepToolName, ToolCapabilities.QueryFocused, ToolHandlerKind.AppScoped),
        new(SessionDiscoveryTools.WikiWrite, ToolCapabilities.QueryFocused, ToolHandlerKind.AppScoped)
    ];

    public IEnumerable<OllamaTool> BuildSchemas(AppRuntimeConfig runtimeConfig)
    {
        if (AgenticToolRegistry.BuildWikiSearchTool(runtimeConfig, lazySchemas: false) is { } search)
            yield return search;
        if (AgenticToolRegistry.BuildWikiGrepTool(runtimeConfig, lazySchemas: false) is { } grep)
            yield return grep;
        if (SessionDiscoveryTools.BuildWikiWrite(runtimeConfig) is { } write)
            yield return write;
    }

    public bool CanExecute(string toolName, AppRuntimeConfig runtimeConfig) =>
        runtimeConfig.GlobalWikiEnabled
        && Describe().Any(r => string.Equals(r.WireName, toolName, StringComparison.OrdinalIgnoreCase));

    public Task<ToolExecutionResult> ExecuteAsync(
        OllamaToolCall toolCall,
        string appId,
        AppRuntimeConfig runtimeConfig,
        CancellationToken cancellationToken = default)
    {
        if (!CanExecute(toolCall.Function.Name, runtimeConfig))
        {
            return Task.FromResult(new ToolExecutionResult
            {
                Output = $"{toolCall.Function.Name} is not available for this app.",
                ExitCode = 1
            });
        }

        if (string.Equals(toolCall.Function.Name, SessionDiscoveryTools.WikiWrite, StringComparison.OrdinalIgnoreCase))
            return ExecuteWriteAsync(toolCall, appId, cancellationToken);

        return string.Equals(toolCall.Function.Name, AgenticToolRegistry.WikiGrepToolName, StringComparison.Ordinal)
            ? ExecuteGrepAsync(toolCall, appId, runtimeConfig, cancellationToken)
            : ExecuteSearchAsync(toolCall, appId, runtimeConfig, cancellationToken);
    }

    private async Task<ToolExecutionResult> ExecuteWriteAsync(
        OllamaToolCall toolCall,
        string appId,
        CancellationToken cancellationToken)
    {
        GlobalWikiDocument? existing = null;
        var preview = WikiWriteRules.Decide(toolCall.Function.Arguments, null);
        if (preview.Ok && preview.DocumentId is not null)
            existing = await _wikiStore.GetAsync(appId, preview.DocumentId, cancellationToken).ConfigureAwait(false);

        var decision = WikiWriteRules.Decide(toolCall.Function.Arguments, existing);
        if (!decision.Ok)
        {
            return new ToolExecutionResult
            {
                Output = decision.Error ?? "wiki_write rejected.",
                ExitCode = 1
            };
        }

        var saved = await _wikiService.UpsertAsync(
            appId,
            decision.DocumentId!,
            new GlobalWikiUpsertRequest
            {
                Title = decision.Title,
                Content = decision.Content!,
                SourceId = WikiWriteRules.SourceId,
                Slug = decision.Slug
            },
            cancellationToken).ConfigureAwait(false);

        return new ToolExecutionResult
        {
            Output = $"Saved {saved.DocumentId} revision {saved.RevisionId}.",
            ExitCode = 0,
            Entities = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["documentId"] = saved.DocumentId,
                ["revisionId"] = saved.RevisionId
            }
        };
    }

    private async Task<ToolExecutionResult> ExecuteSearchAsync(
        OllamaToolCall toolCall,
        string appId,
        AppRuntimeConfig runtimeConfig,
        CancellationToken cancellationToken)
    {
        string query;
        string? sourceId = null;
        DateTimeOffset? asOf = null;
        var topK = GlobalWikiService.DefaultTopK;
        try
        {
            using var doc = JsonDocument.Parse(
                string.IsNullOrWhiteSpace(toolCall.Function.Arguments) ? "{}" : toolCall.Function.Arguments);
            var root = doc.RootElement;
            query = AgenticToolArguments.GetString(root, "query") ?? string.Empty;
            sourceId = AgenticToolArguments.GetString(root, "sourceId");
            topK = AgenticToolArguments.GetInt(root, "topK", topK);
            if (DateTimeOffset.TryParse(
                    AgenticToolArguments.GetString(root, "asOf"),
                    out var asOfVal))
                asOf = asOfVal;
        }
        catch
        {
            return new ToolExecutionResult
            {
                Output = "Invalid wiki_search arguments. Expected JSON with a \"query\" field.",
                ExitCode = 1
            };
        }

        if (string.IsNullOrWhiteSpace(query))
        {
            return new ToolExecutionResult
            {
                Output = "wiki_search requires a non-empty \"query\".",
                ExitCode = 1
            };
        }

        var budget = runtimeConfig.MaxGlobalWikiToolChars > 0
            ? runtimeConfig.MaxGlobalWikiToolChars
            : GlobalWikiService.DefaultBudgetChars;

        var result = await _wikiService.QueryAsync(
            appId,
            new GlobalWikiQueryRequest
            {
                Query = query,
                SourceId = sourceId,
                TopK = topK,
                BudgetChars = budget,
                IncludeIndex = false,
                AsOf = asOf
            },
            budget,
            cancellationToken).ConfigureAwait(false);

        if (result.TotalDocuments == 0 || result.Matches.Count == 0)
        {
            return new ToolExecutionResult
            {
                Output = "No matching documents found in the app knowledge base.",
                ExitCode = 0
            };
        }

        var header = $"Found {result.Matches.Count} match(es) of {result.TotalDocuments} document(s) (asOf={result.AsOf:O}).\n\n";
        return new ToolExecutionResult
        {
            Output = header + result.CompiledMarkdown,
            ExitCode = 0
        };
    }

    private async Task<ToolExecutionResult> ExecuteGrepAsync(
        OllamaToolCall toolCall,
        string appId,
        AppRuntimeConfig runtimeConfig,
        CancellationToken cancellationToken)
    {
        string pattern;
        string? sourceId = null;
        DateTimeOffset? asOf = null;
        var maxHits = 40;
        try
        {
            using var doc = JsonDocument.Parse(
                string.IsNullOrWhiteSpace(toolCall.Function.Arguments) ? "{}" : toolCall.Function.Arguments);
            var root = doc.RootElement;
            pattern = AgenticToolArguments.GetString(root, "pattern") ?? string.Empty;
            sourceId = AgenticToolArguments.GetString(root, "sourceId");
            maxHits = AgenticToolArguments.GetInt(root, "maxHits", maxHits);
            if (DateTimeOffset.TryParse(
                    AgenticToolArguments.GetString(root, "asOf"),
                    out var asOfVal))
                asOf = asOfVal;
        }
        catch
        {
            return new ToolExecutionResult
            {
                Output = "Invalid wiki_grep arguments. Expected JSON with a \"pattern\" field.",
                ExitCode = 1
            };
        }

        if (string.IsNullOrWhiteSpace(pattern))
        {
            return new ToolExecutionResult
            {
                Output = "wiki_grep requires a non-empty \"pattern\".",
                ExitCode = 1
            };
        }

        var budget = runtimeConfig.MaxGlobalWikiToolChars > 0
            ? runtimeConfig.MaxGlobalWikiToolChars
            : GlobalWikiService.DefaultBudgetChars;

        var result = await _wikiService.GrepAsync(
            appId,
            new GlobalWikiGrepRequest
            {
                Pattern = pattern,
                SourceId = sourceId,
                MaxHits = maxHits,
                AsOf = asOf,
                BudgetChars = budget
            },
            budget,
            cancellationToken).ConfigureAwait(false);

        return new ToolExecutionResult
        {
            Output = result.CompiledMarkdown
                     + (result.Truncated ? "\n\n_(results truncated)_" : string.Empty),
            ExitCode = 0
        };
    }
}
