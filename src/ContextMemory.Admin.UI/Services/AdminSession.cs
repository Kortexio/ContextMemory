using ContextMemory.Admin.UI.Models;

namespace ContextMemory.Admin.UI.Services;

public sealed class AdminSession
{
    private readonly IAdminSettingsStorage _storage;
    private readonly AdminUiOptions _options;
    private readonly IAdminOidcPrincipal _oidc;

    public AdminSession(
        IAdminSettingsStorage storage,
        Microsoft.Extensions.Options.IOptions<AdminUiOptions> options,
        IAdminOidcPrincipal oidc)
    {
        _storage = storage;
        _options = options.Value;
        _oidc = oidc;
    }

    public AdminSettings Settings { get; private set; } = new();

    public bool OidcEnabled => _options.OidcEnabled;

    public bool IsOidcAllowed => _oidc.IsAllowed;

    public string EffectiveBearerKey =>
        _options.OidcEnabled ? _options.DefaultMasterKey : Settings.MasterKey;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Settings.ApiBaseUrl)
        && !string.IsNullOrWhiteSpace(EffectiveBearerKey)
        && (!_options.OidcEnabled || _oidc.IsAllowed);

    public event Action? Changed;

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        Settings = await _storage.LoadAsync(cancellationToken).ConfigureAwait(false) ?? new AdminSettings();
        Changed?.Invoke();
    }

    public async Task SaveAsync(AdminSettings settings, CancellationToken cancellationToken = default)
    {
        if (_options.OidcEnabled)
            settings.MasterKey = string.Empty;
        Settings = settings;
        await _storage.SaveAsync(settings, cancellationToken).ConfigureAwait(false);
        Changed?.Invoke();
    }

    public async Task ClearAsync(CancellationToken cancellationToken = default)
    {
        await _storage.ClearAsync(cancellationToken).ConfigureAwait(false);
        Settings = await _storage.LoadAsync(cancellationToken).ConfigureAwait(false) ?? new AdminSettings();
        Changed?.Invoke();
    }
}
