using System.Text.Json;
using System.Text.Json.Serialization;

namespace ContextMemory.Core.Agentic;

/// <summary>
/// App-key config patches may change tenant fields only. Operator settings
/// (stdio command, guardrails, execution tools, egress allowlists) stay as stored.
/// The saved object is always built from the current config so a partial JSON body
/// cannot reset omitted properties to record defaults.
/// </summary>
public static class AppScopedAgenticMerge
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static AppScopedAgenticMergeResult Apply(AgenticConfig current, JsonElement patch)
    {
        if (patch.ValueKind != JsonValueKind.Object)
            return AppScopedAgenticMergeResult.Deny("agentic");

        var saved = Clone(current);

        if (TryGet(patch, "enabled", out var enabledEl))
        {
            if (enabledEl.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                return AppScopedAgenticMergeResult.Deny("agentic.enabled");
            saved = saved with { Enabled = enabledEl.GetBoolean() };
        }

        if (Differs(patch, "promptProfile", saved.PromptProfile))
            return AppScopedAgenticMergeResult.Deny("agentic.promptProfile");
        if (Differs(patch, "harnessMode", saved.HarnessMode))
            return AppScopedAgenticMergeResult.Deny("agentic.harnessMode");
        if (TryGet(patch, "policyPacks", out var packs) && !JsonEquals(packs, saved.PolicyPacks))
            return AppScopedAgenticMergeResult.Deny("agentic.policyPacks");
        if (TryGet(patch, "guardrails", out var guardrails) && !PresentFieldsMatch(guardrails, saved.Guardrails))
            return AppScopedAgenticMergeResult.Deny("agentic.guardrails");

        if (TryGet(patch, "tools", out var tools))
        {
            if (tools.ValueKind != JsonValueKind.Object)
                return AppScopedAgenticMergeResult.Deny("agentic.tools");

            var mergedTools = MergeTools(saved.Tools, tools, out var forbidden);
            if (forbidden is not null)
                return AppScopedAgenticMergeResult.Deny(forbidden);
            saved = saved with { Tools = mergedTools };
        }

        return AppScopedAgenticMergeResult.Allow(saved);
    }

    private static AgenticToolsConfig MergeTools(AgenticToolsConfig current, JsonElement patch, out string? forbidden)
    {
        forbidden = null;
        var tools = current;

        if (TryGet(patch, "execution", out var execution))
        {
            if (!JsonEquals(execution, current.Execution))
            {
                forbidden = "agentic.tools.execution";
                return tools;
            }
        }

        if (TryGet(patch, "integrations", out var integrations))
        {
            var merged = MergeIntegrations(current.Integrations, integrations, out forbidden);
            if (forbidden is not null)
                return tools;
            tools = tools with { Integrations = merged };
        }

        if (TryGet(patch, "maxMcpToolsPerTurn", out var maxTools) && maxTools.TryGetInt32(out var max))
            tools = tools with { MaxMcpToolsPerTurn = max };

        if (TryGet(patch, "queryLexicon", out var lexicon) && !JsonEquals(lexicon, current.QueryLexicon))
        {
            forbidden = "agentic.tools.queryLexicon";
            return tools;
        }

        if (TryGet(patch, "argumentNormalizers", out var normalizers) && !JsonEquals(normalizers, current.ArgumentNormalizers))
        {
            forbidden = "agentic.tools.argumentNormalizers";
            return tools;
        }

        if (TryGet(patch, "http", out var http))
        {
            if (TryGet(http, "allowedHosts", out var hosts) && !JsonEquals(hosts, current.Http.AllowedHosts))
            {
                forbidden = "agentic.tools.http.allowedHosts";
                return tools;
            }

            var next = current.Http;
            if (TryBool(http, "enabled", out var enabled))
                next = next with { Enabled = enabled };
            if (TryInt(http, "timeoutSeconds", out var timeout))
                next = next with { TimeoutSeconds = timeout };
            if (TryInt(http, "maxResponseChars", out var maxChars))
                next = next with { MaxResponseChars = maxChars };
            if (TryBool(http, "allowHttpRequest", out var allowRequest))
                next = next with { AllowHttpRequest = allowRequest };
            if (TryBool(http, "allowWebSearchTool", out var allowSearch))
                next = next with { AllowWebSearchTool = allowSearch };
            tools = tools with { Http = next };
        }

        if (TryGet(patch, "vision", out var vision))
        {
            if (TryGet(vision, "allowedHosts", out var hosts) && !JsonEquals(hosts, current.Vision.AllowedHosts))
            {
                forbidden = "agentic.tools.vision.allowedHosts";
                return tools;
            }

            var next = current.Vision;
            if (TryBool(vision, "enabled", out var enabled))
                next = next with { Enabled = enabled };
            if (TryBool(vision, "forceEnable", out var force))
                next = next with { ForceEnable = force };
            tools = tools with { Vision = next };
        }

        if (TryGet(patch, "browser", out var browser))
        {
            if (TryGet(browser, "allowedHosts", out var hosts) && !JsonEquals(hosts, current.Browser.AllowedHosts))
            {
                forbidden = "agentic.tools.browser.allowedHosts";
                return tools;
            }

            if (TryGet(browser, "sandboxEndpoint", out var endpoint)
                && !JsonEquals(endpoint, current.Browser.SandboxEndpoint))
            {
                forbidden = "agentic.tools.browser.sandboxEndpoint";
                return tools;
            }

            var next = current.Browser;
            if (TryBool(browser, "enabled", out var enabled))
                next = next with { Enabled = enabled };
            if (TryBool(browser, "headless", out var headless))
                next = next with { Headless = headless };
            if (TryInt(browser, "timeoutSeconds", out var timeout))
                next = next with { TimeoutSeconds = timeout };
            tools = tools with { Browser = next };
        }

        if (TryGet(patch, "documents", out var documents) && documents.ValueKind == JsonValueKind.Object)
        {
            var next = current.Documents;
            if (TryBool(documents, "enabled", out var enabled))
                next = next with { Enabled = enabled };
            if (TryInt(documents, "maxBytes", out var maxBytes))
                next = next with { MaxBytes = maxBytes };
            if (TryBool(documents, "persistToWiki", out var persist))
                next = next with { PersistToWiki = persist };
            if (TryInt(documents, "maxExtractChars", out var maxExtract))
                next = next with { MaxExtractChars = maxExtract };
            tools = tools with { Documents = next };
        }

        if (TryGet(patch, "canvas", out var canvas) && TryBool(canvas, "enabled", out var canvasEnabled))
            tools = tools with { Canvas = current.Canvas with { Enabled = canvasEnabled } };

        return tools;
    }

    private static List<IntegrationToolConfig> MergeIntegrations(
        List<IntegrationToolConfig> current,
        JsonElement patch,
        out string? forbidden)
    {
        forbidden = null;
        if (patch.ValueKind != JsonValueKind.Array)
        {
            forbidden = "agentic.tools.integrations";
            return current;
        }

        var merged = current.ToList();
        foreach (var item in patch.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object || !TryGet(item, "name", out var nameEl))
            {
                forbidden = "agentic.tools.integrations";
                return current;
            }

            var name = nameEl.GetString() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(name))
            {
                forbidden = "agentic.tools.integrations";
                return current;
            }

            var index = merged.FindIndex(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
            {
                if (HasOperatorStdio(item))
                {
                    forbidden = OperatorField(item) is { } field
                        ? $"agentic.tools.integrations.{name}.{field}"
                        : $"agentic.tools.integrations.{name}";
                    return current;
                }

                var created = item.Deserialize<IntegrationToolConfig>(Json) ?? new IntegrationToolConfig();
                merged.Add(created with
                {
                    Name = name,
                    Command = null,
                    Args = [],
                    Env = null,
                    WorkingDirectory = null,
                    AllowEgress = false,
                    Transport = string.Equals(created.Transport, "stdio", StringComparison.OrdinalIgnoreCase)
                        ? string.Empty
                        : created.Transport
                });
                continue;
            }

            var existing = merged[index];
            if (OperatorChanged(item, existing, out var changed))
            {
                forbidden = $"agentic.tools.integrations.{name}.{changed}";
                return current;
            }

            merged[index] = OverlayTenantFields(existing, item);
        }

        return merged;
    }

    private static bool HasOperatorStdio(JsonElement item)
    {
        if (TryGet(item, "command", out var command)
            && command.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(command.GetString()))
            return true;
        if (TryGet(item, "args", out var args) && args.ValueKind == JsonValueKind.Array && args.GetArrayLength() > 0)
            return true;
        if (TryGet(item, "cwd", out var cwd)
            && cwd.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(cwd.GetString()))
            return true;
        if (TryGet(item, "env", out var env) && env.ValueKind == JsonValueKind.Object && env.EnumerateObject().Any())
            return true;
        if (TryGet(item, "allowEgress", out var allow) && allow.ValueKind == JsonValueKind.True)
            return true;
        if (TryGet(item, "transport", out var transport)
            && string.Equals(transport.GetString(), "stdio", StringComparison.OrdinalIgnoreCase))
            return true;
        return false;
    }

    private static string? OperatorField(JsonElement item)
    {
        if (TryGet(item, "command", out _))
            return "command";
        if (TryGet(item, "args", out _))
            return "args";
        if (TryGet(item, "cwd", out _))
            return "cwd";
        if (TryGet(item, "env", out _))
            return "env";
        if (TryGet(item, "allowEgress", out _))
            return "allowEgress";
        if (TryGet(item, "transport", out _))
            return "transport";
        return null;
    }

    private static bool OperatorChanged(JsonElement patch, IntegrationToolConfig current, out string field)
    {
        field = string.Empty;
        if (TryGet(patch, "command", out var command) && !JsonEquals(command, current.Command))
        {
            field = "command";
            return true;
        }

        if (TryGet(patch, "args", out var args) && !JsonEquals(args, current.Args))
        {
            field = "args";
            return true;
        }

        if (TryGet(patch, "cwd", out var cwd) && !JsonEquals(cwd, current.WorkingDirectory))
        {
            field = "cwd";
            return true;
        }

        if (TryGet(patch, "env", out var env) && !JsonEquals(env, current.Env ?? new Dictionary<string, string>()))
        {
            field = "env";
            return true;
        }

        if (TryGet(patch, "allowEgress", out var allow) && !JsonEquals(allow, current.AllowEgress))
        {
            field = "allowEgress";
            return true;
        }

        if (TryGet(patch, "transport", out var transport) && !JsonEquals(transport, current.Transport))
        {
            field = "transport";
            return true;
        }

        return false;
    }

    private static IntegrationToolConfig OverlayTenantFields(IntegrationToolConfig current, JsonElement patch)
    {
        var next = current;
        if (TryGet(patch, "url", out var url) && url.ValueKind == JsonValueKind.String)
            next = next with { Url = url.GetString() ?? string.Empty };
        if (TryBool(patch, "enabled", out var enabled))
            next = next with { Enabled = enabled };
        if (TryGet(patch, "description", out var description) && description.ValueKind == JsonValueKind.String)
            next = next with { Description = description.GetString() };
        if (TryGet(patch, "toolAllowlist", out var allow) && allow.ValueKind == JsonValueKind.Array)
            next = next with { ToolAllowlist = allow.Deserialize<List<string>>(Json) ?? [] };
        if (TryGet(patch, "toolDenylist", out var deny) && deny.ValueKind == JsonValueKind.Array)
            next = next with { ToolDenylist = deny.Deserialize<List<string>>(Json) ?? [] };
        if (TryInt(patch, "timeoutSeconds", out var timeout))
            next = next with { TimeoutSeconds = timeout };
        if (TryGet(patch, "credentialRef", out var credential) && credential.ValueKind == JsonValueKind.String)
            next = next with { CredentialRef = credential.GetString() };
        return next;
    }

    private static bool Differs(JsonElement obj, string name, string current)
    {
        if (!TryGet(obj, name, out var value))
            return false;
        return !JsonEquals(value, current);
    }

    private static bool PresentFieldsMatch(JsonElement patch, object current)
    {
        if (patch.ValueKind != JsonValueKind.Object)
            return JsonEquals(patch, current);

        var currentEl = JsonSerializer.SerializeToElement(current, Json);
        foreach (var prop in patch.EnumerateObject())
        {
            if (!TryGet(currentEl, prop.Name, out var stored))
            {
                if (prop.Value.ValueKind is JsonValueKind.Null)
                    continue;
                return false;
            }

            if (!DeepEquals(prop.Value, stored))
                return false;
        }

        return true;
    }

    private static bool JsonEquals(JsonElement patch, object? current)
    {
        if (current is null)
            return patch.ValueKind is JsonValueKind.Null || (patch.ValueKind == JsonValueKind.String && string.IsNullOrEmpty(patch.GetString()));

        var stored = JsonSerializer.SerializeToElement(current, Json);
        return DeepEquals(patch, stored);
    }

    private static bool DeepEquals(JsonElement left, JsonElement right)
    {
        if (left.ValueKind == JsonValueKind.Null && right.ValueKind == JsonValueKind.Null)
            return true;
        if (left.ValueKind != right.ValueKind)
        {
            if (left.ValueKind == JsonValueKind.Null)
                return false;
            if (right.ValueKind == JsonValueKind.Null)
                return false;
            if (left.ValueKind == JsonValueKind.Number && right.ValueKind == JsonValueKind.Number)
                return left.GetDecimal() == right.GetDecimal();
            return false;
        }

        return left.ValueKind switch
        {
            JsonValueKind.Object => ObjectEquals(left, right),
            JsonValueKind.Array => ArrayEquals(left, right),
            JsonValueKind.String => string.Equals(left.GetString(), right.GetString(), StringComparison.Ordinal),
            JsonValueKind.Number => left.GetDecimal() == right.GetDecimal(),
            JsonValueKind.True or JsonValueKind.False => left.GetBoolean() == right.GetBoolean(),
            _ => true
        };
    }

    private static bool ObjectEquals(JsonElement left, JsonElement right)
    {
        var rightMap = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        foreach (var prop in right.EnumerateObject())
            rightMap[prop.Name] = prop.Value;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var prop in left.EnumerateObject())
        {
            seen.Add(prop.Name);
            if (!rightMap.TryGetValue(prop.Name, out var other) || !DeepEquals(prop.Value, other))
                return false;
        }

        foreach (var key in rightMap.Keys)
        {
            if (!seen.Contains(key))
                return false;
        }

        return true;
    }

    private static bool ArrayEquals(JsonElement left, JsonElement right)
    {
        if (left.GetArrayLength() != right.GetArrayLength())
            return false;
        var i = 0;
        foreach (var item in left.EnumerateArray())
        {
            if (!DeepEquals(item, right[i]))
                return false;
            i++;
        }

        return true;
    }

    private static bool TryGet(JsonElement obj, string name, out JsonElement value)
    {
        if (obj.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in obj.EnumerateObject())
            {
                if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = prop.Value;
                    return true;
                }
            }
        }

        value = default;
        return false;
    }

    private static bool TryBool(JsonElement obj, string name, out bool value)
    {
        value = false;
        if (!TryGet(obj, name, out var el) || el.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            return false;
        value = el.GetBoolean();
        return true;
    }

    private static bool TryInt(JsonElement obj, string name, out int value)
    {
        value = 0;
        return TryGet(obj, name, out var el) && el.TryGetInt32(out value);
    }

    private static T Clone<T>(T value) =>
        JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value, Json), Json)!;
}

public sealed record AppScopedAgenticMergeResult(AgenticConfig Agentic, string? ForbiddenField)
{
    public bool IsForbidden => ForbiddenField is not null;

    public static AppScopedAgenticMergeResult Allow(AgenticConfig agentic) => new(agentic, null);

    public static AppScopedAgenticMergeResult Deny(string field) => new(AgenticConfig.Disabled, field);
}
