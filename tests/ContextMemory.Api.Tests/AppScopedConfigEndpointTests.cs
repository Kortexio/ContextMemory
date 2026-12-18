using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ContextMemory.Core.Agentic;
using ContextMemory.Core.Contracts;
using ContextMemory.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ContextMemory.Api.Tests;

public class AppScopedConfigEndpointTests : IClassFixture<StubOllamaWebApplicationFactory>
{
    private readonly StubOllamaWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public AppScopedConfigEndpointTests(StubOllamaWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task AppKey_CannotChangeStdioCommand_AdminKeyCan()
    {
        using var scope = _factory.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IAppConfigStore>();
        await store.UpdateAsync("demo-app", new AppConfigPatchRequest
        {
            Agentic = new AgenticConfig
            {
                Enabled = true,
                Tools = new AgenticToolsConfig
                {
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
            }
        });

        using var forbidden = new HttpRequestMessage(HttpMethod.Patch, "/apps/demo-app/config");
        forbidden.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "test-api-key");
        forbidden.Headers.Add("X-App-Id", "demo-app");
        forbidden.Headers.Add("X-User-Id", "tenant");
        forbidden.Content = new StringContent(
            """{"agentic":{"enabled":true,"tools":{"integrations":[{"name":"local","command":"sh"}]}}}""",
            Encoding.UTF8,
            "application/json");

        var denied = await _client.SendAsync(forbidden);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Equal("node", store.GetConfig("demo-app").Agentic.Tools.Integrations[0].Command);

        using var partial = new HttpRequestMessage(HttpMethod.Patch, "/apps/demo-app/config");
        partial.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "test-api-key");
        partial.Headers.Add("X-App-Id", "demo-app");
        partial.Headers.Add("X-User-Id", "tenant");
        partial.Content = JsonContent.Create(new { llmModel = "llama3.2", agentic = new { enabled = false } });

        var ok = await _client.SendAsync(partial);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var afterPartial = store.GetConfig("demo-app");
        Assert.Equal("llama3.2", afterPartial.LlmModel);
        Assert.False(afterPartial.Agentic.Enabled);
        Assert.Equal("node", afterPartial.Agentic.Tools.Integrations[0].Command);

        using var admin = new HttpRequestMessage(HttpMethod.Patch, "/admin/apps/demo-app/config");
        admin.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "test-master-key");
        admin.Content = JsonContent.Create(new
        {
            agentic = new
            {
                enabled = true,
                tools = new
                {
                    integrations = new[]
                    {
                        new { name = "local", transport = "stdio", command = "python3", args = new[] { "main.py" } }
                    }
                }
            }
        });

        var adminResponse = await _client.SendAsync(admin);
        Assert.Equal(HttpStatusCode.OK, adminResponse.StatusCode);
        Assert.Equal("python3", store.GetConfig("demo-app").Agentic.Tools.Integrations[0].Command);
    }

    [Fact]
    public async Task AppKey_ForbiddenBodyNamesTheField()
    {
        using var scope = _factory.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IAppConfigStore>();
        await store.UpdateAsync("demo-app", new AppConfigPatchRequest
        {
            Agentic = new AgenticConfig
            {
                Guardrails = new AgenticGuardrailsConfig { NetworkEgress = "restricted" }
            }
        });

        using var request = new HttpRequestMessage(HttpMethod.Patch, "/apps/demo-app/config");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "test-api-key");
        request.Headers.Add("X-App-Id", "demo-app");
        request.Headers.Add("X-User-Id", "tenant");
        request.Content = new StringContent(
            """{"agentic":{"guardrails":{"networkEgress":"allowed"}}}""",
            Encoding.UTF8,
            "application/json");

        var response = await _client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        using var doc = JsonDocument.Parse(body);
        Assert.Contains("agentic.guardrails", doc.RootElement.GetProperty("error").GetString(), StringComparison.Ordinal);
    }
}
