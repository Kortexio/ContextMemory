using System.Text;
using System.Text.Json;
using ContextMemory.Core.GlobalWiki;
using ContextMemory.Core.Models;

namespace ContextMemory.Core.Agentic;

public static class WikiWriteRules
{
    public const string SourceId = "agent:memory";
    public const string GrantArtifactId = "session:wiki-write-grant";
    public const int MaxContentChars = 8_000;

    public static WikiWriteDecision Decide(string? argumentsJson, GlobalWikiDocument? existing)
    {
        string? title;
        string? content;
        string? documentId;
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(argumentsJson) ? "{}" : argumentsJson);
            var root = doc.RootElement;
            title = AgenticToolArguments.GetString(root, "title");
            content = AgenticToolArguments.GetString(root, "content");
            documentId = AgenticToolArguments.GetString(root, "documentId");
        }
        catch (JsonException)
        {
            return WikiWriteDecision.Reject("Invalid wiki_write arguments. Expected JSON with title and content.");
        }

        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(content))
            return WikiWriteDecision.Reject("wiki_write requires title and content.");

        if (content.Length > MaxContentChars)
            return WikiWriteDecision.Reject($"wiki_write content exceeds {MaxContentChars} characters.");

        var id = string.IsNullOrWhiteSpace(documentId)
            ? "memory:" + Slug(title)
            : documentId.Trim();

        if (!id.StartsWith("memory:", StringComparison.OrdinalIgnoreCase))
            return WikiWriteDecision.Reject("wiki_write documentId must start with memory:.");

        if (GlobalWikiCatalog.IsReservedDocument(id))
            return WikiWriteDecision.Reject("wiki_write cannot replace a reserved wiki document.");

        if (existing is not null
            && !string.Equals(existing.SourceId, SourceId, StringComparison.OrdinalIgnoreCase))
        {
            return WikiWriteDecision.Reject(
                "wiki_write only replaces notes this agent already wrote (source agent:memory).");
        }

        return WikiWriteDecision.Accept(id, title.Trim(), content, Slug(title));
    }

    public static string Slug(string title)
    {
        var builder = new StringBuilder();
        foreach (var ch in title.Trim().ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(ch))
                builder.Append(ch);
            else if (builder.Length > 0 && builder[^1] != '-')
                builder.Append('-');
        }

        var slug = builder.ToString().Trim('-');
        if (slug.Length == 0)
            return "note";
        return slug.Length <= 80 ? slug : slug[..80].Trim('-');
    }
}

public sealed record WikiWriteDecision(bool Ok, string? Error, string? DocumentId, string? Title, string? Content, string? Slug)
{
    public static WikiWriteDecision Reject(string error) => new(false, error, null, null, null, null);

    public static WikiWriteDecision Accept(string documentId, string title, string content, string slug) =>
        new(true, null, documentId, title, content, slug);
}

public static class AskUserArguments
{
    public static string? ReadQuestion(string? argumentsJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(argumentsJson) ? "{}" : argumentsJson);
            return AgenticToolArguments.GetString(doc.RootElement, "question");
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static string? ReadAnswer(string? argumentsJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(argumentsJson) ? "{}" : argumentsJson);
            return AgenticToolArguments.GetString(doc.RootElement, "answer");
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static string WithAnswer(string? argumentsJson, string answer)
    {
        var question = ReadQuestion(argumentsJson) ?? string.Empty;
        return JsonSerializer.Serialize(new { question, answer });
    }
}
