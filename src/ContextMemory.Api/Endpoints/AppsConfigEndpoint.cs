using System.Text.Json;
using ContextMemory.Api.Middleware;
using ContextMemory.Core.Agentic;
using ContextMemory.Core.Contracts;
using ContextMemory.Core.Models;

namespace ContextMemory.Api.Endpoints;

public static class AppsConfigEndpoint
{
    private static readonly JsonSerializerOptions PatchJson = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    public static void MapAppsConfigEndpoints(this WebApplication app)
    {
        app.MapGet("/apps/{appId}/config", GetConfigAsync);
        app.MapPatch("/apps/{appId}/config", PatchConfigAsync);
    }

    private static IResult GetConfigAsync(
        HttpContext httpContext,
        string appId,
        IAppConfigStore appConfigStore)
    {
        if (!ValidateAppAccess(httpContext, appId, out var error))
            return error!;

        return Results.Json(appConfigStore.GetConfig(appId));
    }

    private static async Task<IResult> PatchConfigAsync(
        HttpContext httpContext,
        string appId,
        JsonElement body,
        IAppConfigStore appConfigStore,
        CancellationToken cancellationToken)
    {
        if (!ValidateAppAccess(httpContext, appId, out var error))
            return error!;

        if (body.ValueKind != JsonValueKind.Object)
        {
            return Results.Json(
                new { error = "Config patch must be a JSON object." },
                statusCode: StatusCodes.Status400BadRequest);
        }

        var patch = body.Deserialize<AppConfigPatchRequest>(PatchJson) ?? new AppConfigPatchRequest();
        if (body.TryGetProperty("agentic", out var agenticEl) && agenticEl.ValueKind == JsonValueKind.Object)
        {
            var current = appConfigStore.GetConfig(appId);
            var merged = AppScopedAgenticMerge.Apply(current.Agentic, agenticEl);
            if (merged.IsForbidden)
            {
                return Results.Json(
                    new { error = $"App credentials cannot change '{merged.ForbiddenField}'. Operator settings require the master key." },
                    statusCode: StatusCodes.Status403Forbidden);
            }

            patch = patch with { Agentic = merged.Agentic };
        }
        else
        {
            patch = patch with { Agentic = null };
        }

        var updated = await appConfigStore
            .UpdateAsync(appId, patch, cancellationToken)
            .ConfigureAwait(false);

        return Results.Json(updated);
    }

    private static bool ValidateAppAccess(HttpContext httpContext, string appId, out IResult? error)
    {
        error = null;
        var headerAppId = httpContext.Items[AuthMiddleware.AppIdItemKey] as string;

        if (!string.Equals(headerAppId, appId, StringComparison.Ordinal))
        {
            error = Results.Json(
                new { error = "X-App-Id does not match the requested appId." },
                statusCode: StatusCodes.Status403Forbidden);
            return false;
        }

        return true;
    }
}

