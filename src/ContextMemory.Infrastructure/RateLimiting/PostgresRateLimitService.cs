using System.Data;
using System.Data.Common;
using ContextMemory.Core.Contracts;
using ContextMemory.Core.Models;
using ContextMemory.Infrastructure.Persistence.Postgres;
using Microsoft.EntityFrameworkCore;

namespace ContextMemory.Infrastructure.RateLimiting;

public sealed class PostgresRateLimitService : IRateLimitService
{
    private readonly IDbContextFactory<ContextMemoryDbContext> _factory;
    private readonly SemaphoreSlim _schemaGate = new(1, 1);
    private bool _schemaReady;

    public PostgresRateLimitService(IDbContextFactory<ContextMemoryDbContext> factory) =>
        _factory = factory;

    public async Task<RateLimitAcquireResult> TryAcquireAsync(
        string appId,
        string userId,
        int estimatedTokens,
        RateLimitConfig config,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await EnsureSchemaAsync(db, cancellationToken).ConfigureAwait(false);
        var connection = db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        var appRequests = await TouchAsync(connection, $"app:{appId}:rpm", 1, 0, cancellationToken).ConfigureAwait(false);
        if (appRequests.Requests > Math.Max(1, config.RequestsPerMinute))
            return RateLimitAcquireResult.Rejected(60);

        var userRequests = await TouchAsync(connection, $"user:{appId}:{userId}:rpm", 1, 0, cancellationToken)
            .ConfigureAwait(false);
        if (userRequests.Requests > Math.Max(1, config.UserRequestsPerMinute))
            return RateLimitAcquireResult.Rejected(60);

        var tokens = await TouchAsync(connection, $"app:{appId}:tpm", 0, Math.Max(0, estimatedTokens), cancellationToken)
            .ConfigureAwait(false);
        if (tokens.Tokens > Math.Max(1000, config.TokensPerMinute))
            return RateLimitAcquireResult.Rejected(60);

        return RateLimitAcquireResult.Success();
    }

    public async Task ChargeAdditionalAsync(
        string appId,
        int additionalTokens,
        int additionalRequests = 0,
        CancellationToken cancellationToken = default)
    {
        if (additionalTokens <= 0 && additionalRequests <= 0)
            return;

        await using var db = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await EnsureSchemaAsync(db, cancellationToken).ConfigureAwait(false);
        var connection = db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        if (additionalRequests > 0)
            await TouchAsync(connection, $"app:{appId}:rpm", additionalRequests, 0, cancellationToken).ConfigureAwait(false);
        if (additionalTokens > 0)
            await TouchAsync(connection, $"app:{appId}:tpm", 0, additionalTokens, cancellationToken).ConfigureAwait(false);
    }

    private async Task EnsureSchemaAsync(ContextMemoryDbContext db, CancellationToken cancellationToken)
    {
        if (_schemaReady)
            return;

        await _schemaGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_schemaReady)
                return;

            await db.Database.ExecuteSqlRawAsync(
                """
                CREATE TABLE IF NOT EXISTS rate_limit_windows (
                    bucket_key text PRIMARY KEY,
                    window_start timestamp with time zone NOT NULL,
                    request_count integer NOT NULL,
                    tokens_used integer NOT NULL
                );
                """,
                cancellationToken).ConfigureAwait(false);
            _schemaReady = true;
        }
        finally
        {
            _schemaGate.Release();
        }
    }

    private static async Task<(int Requests, int Tokens)> TouchAsync(
        DbConnection connection,
        string key,
        int addRequests,
        int addTokens,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO rate_limit_windows (bucket_key, window_start, request_count, tokens_used)
            VALUES (@key, date_trunc('minute', now() AT TIME ZONE 'utc'), @req, @tok)
            ON CONFLICT (bucket_key) DO UPDATE SET
              request_count = CASE
                WHEN rate_limit_windows.window_start < date_trunc('minute', now() AT TIME ZONE 'utc') THEN @req
                ELSE rate_limit_windows.request_count + @req END,
              tokens_used = CASE
                WHEN rate_limit_windows.window_start < date_trunc('minute', now() AT TIME ZONE 'utc') THEN @tok
                ELSE rate_limit_windows.tokens_used + @tok END,
              window_start = CASE
                WHEN rate_limit_windows.window_start < date_trunc('minute', now() AT TIME ZONE 'utc')
                THEN date_trunc('minute', now() AT TIME ZONE 'utc')
                ELSE rate_limit_windows.window_start END
            RETURNING request_count, tokens_used
            """;

        Add(command, "@key", key);
        Add(command, "@req", addRequests);
        Add(command, "@tok", addTokens);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            return (addRequests, addTokens);

        return (reader.GetInt32(0), reader.GetInt32(1));
    }

    private static void Add(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
