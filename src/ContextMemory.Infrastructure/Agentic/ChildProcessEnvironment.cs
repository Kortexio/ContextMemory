namespace ContextMemory.Infrastructure.Agentic;

/// <summary>
/// Environment passed to a tenant-configured child process.
/// The API and sidecar process environments are not inherited.
/// </summary>
public static class ChildProcessEnvironment
{
    private static readonly HashSet<string> Denied = new(StringComparer.OrdinalIgnoreCase)
    {
        "PATH",
        "PATHEXT",
        "SystemRoot",
        "NODE_OPTIONS",
        "LD_PRELOAD",
        "LD_LIBRARY_PATH",
        "MCP_RUNTIME_TOKEN",
        "SANDBOX_RUNTIME_TOKEN"
    };

    public static Dictionary<string, string> ForChild(IReadOnlyDictionary<string, string>? requested)
    {
        var env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        CopyBaseline(env, "PATH");
        if (OperatingSystem.IsWindows())
        {
            CopyBaseline(env, "SystemRoot");
            CopyBaseline(env, "PATHEXT");
        }

        if (requested is null)
            return env;

        foreach (var (key, value) in requested)
        {
            if (string.IsNullOrWhiteSpace(key) || Denied.Contains(key))
                continue;
            env[key] = value;
        }

        return env;
    }

    public static Dictionary<string, string> SanitizeRequested(IReadOnlyDictionary<string, string>? requested)
    {
        var env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (requested is null)
            return env;

        foreach (var (key, value) in requested)
        {
            if (string.IsNullOrWhiteSpace(key) || Denied.Contains(key))
                continue;
            env[key] = value;
        }

        return env;
    }

    private static void CopyBaseline(Dictionary<string, string> env, string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        if (!string.IsNullOrEmpty(value))
            env[name] = value;
    }
}
