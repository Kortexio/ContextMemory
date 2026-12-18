using System.Security.Claims;
using ContextMemory.Admin.UI;
using ContextMemory.Admin.UI.Services;
using Microsoft.Extensions.Options;

namespace ContextMemory.Admin.Web;

public sealed class AdminOidcPrincipal : IAdminOidcPrincipal
{
    private readonly IHttpContextAccessor _http;
    private readonly AdminUiOptions _options;

    public AdminOidcPrincipal(IHttpContextAccessor http, IOptions<AdminUiOptions> options)
    {
        _http = http;
        _options = options.Value;
    }

    public bool IsAuthenticated =>
        _http.HttpContext?.User.Identity?.IsAuthenticated == true;

    public bool IsAllowed
    {
        get
        {
            var user = _http.HttpContext?.User;
            if (user?.Identity?.IsAuthenticated != true)
                return false;

            var subject = user.FindFirst("sub")?.Value
                ?? user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!string.IsNullOrWhiteSpace(subject)
                && _options.AllowedSubjects.Contains(subject, StringComparer.Ordinal))
                return true;

            var groups = user.FindAll("groups").Select(claim => claim.Value)
                .Concat(user.FindAll("group").Select(claim => claim.Value));
            return groups.Any(group => _options.AllowedGroups.Contains(group, StringComparer.Ordinal));
        }
    }
}
