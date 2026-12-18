using ContextMemory.Core.Agentic;
using ContextMemory.Core.Contracts;
using ContextMemory.Core.Models;
using ContextMemory.Core.RateLimiting;
using ContextMemory.Core.Session;
using Xunit;

namespace ContextMemory.Api.Tests;

public sealed class WikiWriteRulesTests
{
    [Fact]
    public void EmptyId_BecomesMemorySlug()
    {
        var decision = WikiWriteRules.Decide("""{"title":"Office Hours","content":"Tue 10:00"}""", null);

        Assert.True(decision.Ok);
        Assert.Equal("memory:office-hours", decision.DocumentId);
        Assert.Equal(WikiWriteRules.SourceId, "agent:memory");
    }

    [Fact]
    public void IdOutsideMemoryPrefix_IsRejected()
    {
        var decision = WikiWriteRules.Decide(
            """{"title":"x","content":"y","documentId":"jira:ABC-1"}""",
            null);

        Assert.False(decision.Ok);
        Assert.Contains("memory:", decision.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void ReservedId_IsRejected()
    {
        var decision = WikiWriteRules.Decide(
            """{"title":"x","content":"y","documentId":"wiki:catalog"}""",
            null);

        Assert.False(decision.Ok);
    }

    [Fact]
    public void OtherSource_IsRejected()
    {
        var existing = new GlobalWikiDocument
        {
            AppId = "app",
            DocumentId = "memory:note",
            Slug = "note",
            Title = "Note",
            Content = "old",
            SourceId = "confluence"
        };

        var decision = WikiWriteRules.Decide(
            """{"title":"Note","content":"new","documentId":"memory:note"}""",
            existing);

        Assert.False(decision.Ok);
        Assert.Contains("agent:memory", decision.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void SameSource_IsAccepted()
    {
        var existing = new GlobalWikiDocument
        {
            AppId = "app",
            DocumentId = "memory:note",
            Slug = "note",
            Title = "Note",
            Content = "old",
            SourceId = WikiWriteRules.SourceId
        };

        var decision = WikiWriteRules.Decide(
            """{"title":"Note","content":"new","documentId":"memory:note"}""",
            existing);

        Assert.True(decision.Ok);
    }
}

public sealed class AskUserConfirmationTests
{
    [Fact]
    public async Task ConfirmWord_IsTheAnswer_NotAnApproval()
    {
        var pending = new MemoryPendingStore
        {
            State = Pending("ask_user", AgenticPendingKinds.AskUser, """{"question":"What is the code?"}""")
        };
        var artifacts = new MemoryArtifactStore();
        var flow = new AgentConfirmationFlow(pending, new MemorySessionStore(), artifacts);

        var result = await flow.TryResolvePendingAsync("app", "user", "session", "my code is confirm", null);

        Assert.False(result.IsResolved);
        Assert.NotNull(result.ConfirmedPending);
        Assert.Equal("ask_user", result.ConfirmedPending!.ToolName);
        Assert.Contains("my code is confirm", result.ConfirmedPending.Arguments, StringComparison.Ordinal);
        Assert.Null(await artifacts.ReadAsync("app", "user", "session", WikiWriteRules.GrantArtifactId));
    }

    [Fact]
    public async Task Cancel_ClearsTheQuestion()
    {
        var pending = new MemoryPendingStore
        {
            State = Pending("ask_user", AgenticPendingKinds.AskUser, """{"question":"Name?"}""")
        };
        var flow = new AgentConfirmationFlow(pending, new MemorySessionStore(), new MemoryArtifactStore());

        var result = await flow.TryResolvePendingAsync("app", "user", "session", "cancel", null);

        Assert.True(result.IsResolved);
        Assert.Null(pending.State);
    }

    [Fact]
    public async Task WikiWriteConfirm_PersistsTheSessionGrant()
    {
        var pending = new MemoryPendingStore
        {
            State = Pending("wiki_write", AgenticPendingKinds.WikiWrite, """{"title":"n","content":"c"}""")
        };
        var artifacts = new MemoryArtifactStore();
        var flow = new AgentConfirmationFlow(pending, new MemorySessionStore(), artifacts);

        var result = await flow.TryResolvePendingAsync("app", "user", "session", "confirm", null);

        Assert.False(result.IsResolved);
        Assert.Equal("wiki_write", result.ConfirmedPending!.ToolName);
        Assert.Equal("1", await artifacts.ReadAsync("app", "user", "session", WikiWriteRules.GrantArtifactId));
    }

    private static AgenticPendingState Pending(string tool, string kind, string arguments) =>
        new()
        {
            PendingId = "pend1",
            ToolName = tool,
            Arguments = arguments,
            MatchedKeyword = "What is the code?",
            Iteration = 1,
            Kind = kind
        };

    private sealed class MemoryPendingStore : IAgenticPendingStore
    {
        public AgenticPendingState? State;

        public Task<AgenticPendingState?> TryLoadAsync(string appId, string userId, string sessionId, CancellationToken cancellationToken = default) =>
            Task.FromResult(State);

        public Task SaveAsync(string appId, string userId, string sessionId, AgenticPendingState state, CancellationToken cancellationToken = default)
        {
            State = state;
            return Task.CompletedTask;
        }

        public Task ClearAsync(string appId, string userId, string sessionId, CancellationToken cancellationToken = default)
        {
            State = null;
            return Task.CompletedTask;
        }
    }

    private sealed class MemoryArtifactStore : ISessionArtifactStore
    {
        private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);

        public Task WriteAsync(string appId, string userId, string sessionId, string artifactId, string content, CancellationToken cancellationToken = default)
        {
            _values[artifactId] = content;
            return Task.CompletedTask;
        }

        public Task<string?> ReadAsync(string appId, string userId, string sessionId, string artifactId, CancellationToken cancellationToken = default) =>
            Task.FromResult(_values.TryGetValue(artifactId, out var value) ? value : null);

        public Task<string?> TailAsync(string appId, string userId, string sessionId, string artifactId, int maxChars, CancellationToken cancellationToken = default) =>
            ReadAsync(appId, userId, sessionId, artifactId, cancellationToken);
    }

    private sealed class MemorySessionStore : ISessionStore
    {
        public Task ApplyWikiUpdateAsync(string appId, string userId, string sessionId, SessionWikiUpdate update, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<SessionSnapshot> LoadAsync(string appId, string userId, string sessionId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task EnsureInitializedAsync(string appId, string userId, string sessionId, string appSchema, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task AppendMessagesAsync(string appId, string userId, string sessionId, IEnumerable<OllamaMessage> messages, int maxMessages, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<int> DeleteSessionsOlderThanAsync(string appId, DateTimeOffset olderThan, CancellationToken cancellationToken = default) =>
            Task.FromResult(0);

        public Task<int> DeleteSessionsForUserAsync(string appId, string userId, CancellationToken cancellationToken = default) =>
            Task.FromResult(0);
    }
}

public sealed class RateLimitStoreSelectionTests
{
    [Fact]
    public void Memory_IsTheDefault()
    {
        Assert.False(RateLimitStoreSelection.UsePostgres(null, "File"));
        Assert.False(RateLimitStoreSelection.UsePostgres("Memory", "File"));
    }

    [Fact]
    public void PostgresStore_RequiresPostgresPersistence()
    {
        Assert.True(RateLimitStoreSelection.UsePostgres("Postgres", "Postgres"));
        Assert.Throws<InvalidOperationException>(() => RateLimitStoreSelection.UsePostgres("Postgres", "File"));
        Assert.Throws<InvalidOperationException>(() => RateLimitStoreSelection.UsePostgres("Redis", "Postgres"));
    }
}
