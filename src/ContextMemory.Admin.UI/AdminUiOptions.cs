namespace ContextMemory.Admin.UI;

public sealed class AdminUiOptions
{
    public const string SectionName = "Admin";

    /// <summary>Base URL used by the Admin server HttpClient (e.g. http://api:8080 in Docker).</summary>
    public string DefaultApiBaseUrl { get; set; } = "http://localhost:5100";

    /// <summary>URL shown to humans in the browser (e.g. http://localhost:5100).</summary>
    public string PublicApiBaseUrl { get; set; } = "http://localhost:5100";

    /// <summary>Optional pre-filled master key for local/dev (never use in production).</summary>
    public string DefaultMasterKey { get; set; } = string.Empty;

    /// <summary>Folder with markdown docs (repo <c>docs/</c>). Env: Admin__DocsPath.</summary>
    public string DocsPath { get; set; } = string.Empty;

    /// <summary>OIDC authority. Empty keeps the browser master-key flow.</summary>
    public string OidcAuthority { get; set; } = string.Empty;

    public string OidcClientId { get; set; } = string.Empty;

    public string OidcClientSecret { get; set; } = string.Empty;

    /// <summary>Comma-separated subject (<c>sub</c>) allowlist. Required when OIDC is on, unless groups are set.</summary>
    public string OidcAllowedSubjects { get; set; } = string.Empty;

    /// <summary>Comma-separated group claim allowlist.</summary>
    public string OidcAllowedGroups { get; set; } = string.Empty;

    public bool OidcEnabled =>
        !string.IsNullOrWhiteSpace(OidcAuthority) && !string.IsNullOrWhiteSpace(OidcClientId);

    public IReadOnlyList<string> AllowedSubjects => SplitList(OidcAllowedSubjects);

    public IReadOnlyList<string> AllowedGroups => SplitList(OidcAllowedGroups);

    private static IReadOnlyList<string> SplitList(string raw) =>
        raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
