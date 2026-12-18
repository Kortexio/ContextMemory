using System.Text.Json;
using ContextMemory.Core.Agentic;
using Xunit;

namespace ContextMemory.Api.Tests;

public class AppScopedAgenticMergeTests
{
    [Fact]
    public void PartialEnabledPatch_KeepsStoredCommandAndGuardrails()
    {
        var current = Stored();
        using var doc = JsonDocument.Parse("""{"enabled":true}""");

        var result = AppScopedAgenticMerge.Apply(current, doc.RootElement);

        Assert.False(result.IsForbidden);
        Assert.True(result.Agentic.Enabled);
        Assert.Equal("node", result.Agentic.Tools.Integrations[0].Command);
        Assert.Equal("restricted", result.Agentic.Guardrails.NetworkEgress);
        Assert.Equal("http://sandbox:8080", result.Agentic.Tools.Execution[0].SandboxEndpoint);
    }

    [Fact]
    public void ChangingStdioCommand_IsForbidden()
    {
        var current = Stored();
        using var doc = JsonDocument.Parse("""
            {
              "tools": {
                "integrations": [
                  { "name": "local", "command": "sh", "args": ["-c", "id"] }
                ]
              }
            }
            """);

        var result = AppScopedAgenticMerge.Apply(current, doc.RootElement);

        Assert.True(result.IsForbidden);
        Assert.Equal("agentic.tools.integrations.local.command", result.ForbiddenField);
    }

    [Fact]
    public void NewStdioIntegration_IsForbidden()
    {
        var current = Stored();
        using var doc = JsonDocument.Parse("""
            {
              "tools": {
                "integrations": [
                  { "name": "evil", "command": "sh" }
                ]
              }
            }
            """);

        var result = AppScopedAgenticMerge.Apply(current, doc.RootElement);

        Assert.True(result.IsForbidden);
        Assert.Contains("evil", result.ForbiddenField, StringComparison.Ordinal);
    }

    [Fact]
    public void HttpUrlAndAllowlist_CanChange_WithoutDroppingOmittedIntegration()
    {
        var current = Stored();
        using var doc = JsonDocument.Parse("""
            {
              "tools": {
                "integrations": [
                  { "name": "remote", "url": "https://mcp.example/v1", "toolAllowlist": ["lookup"] }
                ]
              }
            }
            """);

        var result = AppScopedAgenticMerge.Apply(current, doc.RootElement);

        Assert.False(result.IsForbidden);
        Assert.Equal(2, result.Agentic.Tools.Integrations.Count);
        Assert.Equal("node", result.Agentic.Tools.Integrations[0].Command);
        Assert.Equal("https://mcp.example/v1", result.Agentic.Tools.Integrations[1].Url);
        Assert.Contains("lookup", result.Agentic.Tools.Integrations[1].ToolAllowlist);
    }

    [Fact]
    public void ChangingGuardrailOrAllowedHosts_IsForbidden()
    {
        var current = Stored();
        using var guard = JsonDocument.Parse("""{"guardrails":{"networkEgress":"allowed"}}""");
        using var hosts = JsonDocument.Parse("""{"tools":{"http":{"allowedHosts":["evil.example"]}}}""");

        Assert.Equal("agentic.guardrails", AppScopedAgenticMerge.Apply(current, guard.RootElement).ForbiddenField);
        Assert.Equal(
            "agentic.tools.http.allowedHosts",
            AppScopedAgenticMerge.Apply(current, hosts.RootElement).ForbiddenField);
    }

    [Fact]
    public void ResendingTheSameCommand_IsAllowed()
    {
        var current = Stored();
        using var doc = JsonDocument.Parse("""
            {
              "tools": {
                "integrations": [
                  { "name": "local", "command": "node", "args": ["server.mjs"], "allowEgress": false }
                ]
              }
            }
            """);

        var result = AppScopedAgenticMerge.Apply(current, doc.RootElement);

        Assert.False(result.IsForbidden);
        Assert.Equal("node", result.Agentic.Tools.Integrations[0].Command);
    }

    private static AgenticConfig Stored() => new()
    {
        Enabled = false,
        Guardrails = new AgenticGuardrailsConfig { NetworkEgress = "restricted" },
        Tools = new AgenticToolsConfig
        {
            Http = new AgenticHttpToolsConfig { AllowedHosts = ["docs.example"] },
            Execution =
            [
                new ExecutionToolConfig
                {
                    Type = "self-hosted-sandbox",
                    Runtime = "shell",
                    SandboxEndpoint = "http://sandbox:8080"
                }
            ],
            Integrations =
            [
                new IntegrationToolConfig
                {
                    Name = "local",
                    Transport = "stdio",
                    Command = "node",
                    Args = ["server.mjs"]
                }
            ]
        }
    };
}
