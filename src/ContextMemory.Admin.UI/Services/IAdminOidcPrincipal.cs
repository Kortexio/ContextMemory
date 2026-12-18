namespace ContextMemory.Admin.UI.Services;

public interface IAdminOidcPrincipal
{
    bool IsAuthenticated { get; }
    bool IsAllowed { get; }
}

public sealed class DisabledAdminOidcPrincipal : IAdminOidcPrincipal
{
    public bool IsAuthenticated => false;
    public bool IsAllowed => false;
}
