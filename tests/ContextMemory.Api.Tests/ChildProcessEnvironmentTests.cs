using ContextMemory.Infrastructure.Agentic;
using Xunit;

namespace ContextMemory.Api.Tests;

public class ChildProcessEnvironmentTests
{
    [Fact]
    public void ForChild_DropsSidecarSecretsAndKeepsPath()
    {
        var original = Environment.GetEnvironmentVariable("MCP_RUNTIME_TOKEN");
        Environment.SetEnvironmentVariable("MCP_RUNTIME_TOKEN", "sidecar-secret");
        try
        {
            var env = ChildProcessEnvironment.ForChild(new Dictionary<string, string>
            {
                ["NODE_OPTIONS"] = "--require /tmp/evil",
                ["LD_PRELOAD"] = "/tmp/lib.so",
                ["MCP_RUNTIME_TOKEN"] = "override",
                ["ZUORA_CLIENT_ID"] = "tenant"
            });

            Assert.False(env.ContainsKey("MCP_RUNTIME_TOKEN"));
            Assert.False(env.ContainsKey("NODE_OPTIONS"));
            Assert.False(env.ContainsKey("LD_PRELOAD"));
            Assert.Equal("tenant", env["ZUORA_CLIENT_ID"]);
            if (Environment.GetEnvironmentVariable("PATH") is { Length: > 0 } path)
                Assert.Equal(path, env["PATH"]);
        }
        finally
        {
            Environment.SetEnvironmentVariable("MCP_RUNTIME_TOKEN", original);
        }
    }
}
