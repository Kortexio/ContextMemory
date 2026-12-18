using ContextMemory.Admin.UI;
using ContextMemory.Admin.UI.Services;
using ContextMemory.Admin.Web.Components;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddContextMemoryAdminUi();
builder.Services.AddHttpContextAccessor();
builder.Services.AddCascadingAuthenticationState();

var adminOptions = builder.Configuration.GetSection(AdminUiOptions.SectionName).Get<AdminUiOptions>() ?? new AdminUiOptions();
if (adminOptions.OidcEnabled)
{
    if (adminOptions.AllowedSubjects.Count == 0 && adminOptions.AllowedGroups.Count == 0)
    {
        throw new InvalidOperationException(
            "Admin OIDC is enabled but Admin:OidcAllowedSubjects and Admin:OidcAllowedGroups are both empty.");
    }

    if (string.IsNullOrWhiteSpace(adminOptions.DefaultMasterKey))
    {
        throw new InvalidOperationException(
            "Admin OIDC is enabled but Admin:DefaultMasterKey is empty. The browser must not hold the master key.");
    }

    builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
        .AddCookie(options =>
        {
            options.LoginPath = "/auth/login";
        })
        .AddOpenIdConnect(options =>
        {
            options.Authority = adminOptions.OidcAuthority;
            options.ClientId = adminOptions.OidcClientId;
            options.ClientSecret = adminOptions.OidcClientSecret;
            options.ResponseType = "code";
            options.SaveTokens = false;
            options.GetClaimsFromUserInfoEndpoint = true;
            options.Scope.Add("openid");
            options.Scope.Add("profile");
        });
    builder.Services.AddAuthorization();
    builder.Services.AddScoped<IAdminOidcPrincipal, ContextMemory.Admin.Web.AdminOidcPrincipal>();
}
builder.Services.PostConfigure<AdminUiOptions>(options =>
{
    if (!string.IsNullOrWhiteSpace(options.DocsPath) && Directory.Exists(options.DocsPath))
        return;

    foreach (var candidate in new[]
             {
                 Path.Combine(builder.Environment.ContentRootPath, "docs"),
                 Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, "..", "..", "..", "docs")),
                 Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "docs")),
             })
    {
        if (Directory.Exists(candidate))
        {
            options.DocsPath = candidate;
            break;
        }
    }
});

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

if (adminOptions.OidcEnabled)
{
    app.UseAuthentication();
    app.UseAuthorization();
}

app.UseAntiforgery();
app.MapStaticAssets();
if (adminOptions.OidcEnabled)
{
    app.MapGet("/auth/login", () =>
        Results.Challenge(
            new Microsoft.AspNetCore.Authentication.AuthenticationProperties { RedirectUri = "/" },
            [OpenIdConnectDefaults.AuthenticationScheme]));

    app.MapPost("/auth/logout", async (HttpContext http) =>
    {
        await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        await http.SignOutAsync(
            OpenIdConnectDefaults.AuthenticationScheme,
            new Microsoft.AspNetCore.Authentication.AuthenticationProperties { RedirectUri = "/" });
    });
}

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .AddAdditionalAssemblies(typeof(AdminUiAssemblyMarker).Assembly);

app.Run();
