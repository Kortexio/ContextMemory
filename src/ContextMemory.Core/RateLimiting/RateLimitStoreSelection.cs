using ContextMemory.Core.Persistence;

namespace ContextMemory.Core.RateLimiting;

public static class RateLimitStoreSelection
{
    public const string Memory = "Memory";
    public const string Postgres = "Postgres";

    public static bool UsePostgres(string? rateLimitStore, string? persistenceProvider)
    {
        if (string.IsNullOrWhiteSpace(rateLimitStore)
            || string.Equals(rateLimitStore, Memory, StringComparison.OrdinalIgnoreCase))
            return false;

        if (!string.Equals(rateLimitStore, Postgres, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Unknown ContextMemory:RateLimitStore '{rateLimitStore}'. Use Memory or Postgres.");
        }

        if (!PersistenceProviders.IsPostgres(persistenceProvider))
        {
            throw new InvalidOperationException(
                "ContextMemory:RateLimitStore is Postgres but PersistenceProvider is not Postgres. "
                + "The shared rate-limit store uses the same database as the rest of the app.");
        }

        return true;
    }
}
