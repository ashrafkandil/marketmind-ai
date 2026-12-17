using System.Data;
using MarketMind.Application.Common;
using MarketMind.Application.Contracts.Persistence;
using MarketMind.Domain.Observations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using NpgsqlTypes;

namespace MarketMind.Persistence.PostgreSql.Repositories;

/// <summary>
/// Provider-specific observation store. Bulk upsert and as-of selection use
/// PostgreSQL SQL (UNNEST + ON CONFLICT, DISTINCT ON) entirely inside the adapter.
/// </summary>
internal sealed class PostgreSqlObservationStore : IObservationStore
{
    private const string UpsertSql = """
        INSERT INTO observations (tenant_id, instrument_id, observed_at, vintage_id, value, available_at, source_snapshot_id)
        SELECT @tenant_id, x.instrument_id, x.observed_at, x.vintage_id, x.value, x.available_at, x.source_snapshot_id
        FROM unnest(@instrument_ids, @observed_ats, @vintage_ids, @values, @available_ats, @source_snapshot_ids)
             AS x(instrument_id, observed_at, vintage_id, value, available_at, source_snapshot_id)
        ON CONFLICT (tenant_id, instrument_id, observed_at, vintage_id)
        DO UPDATE SET
            value = EXCLUDED.value,
            available_at = EXCLUDED.available_at,
            source_snapshot_id = EXCLUDED.source_snapshot_id
        WHERE observations.value IS DISTINCT FROM EXCLUDED.value
           OR observations.available_at IS DISTINCT FROM EXCLUDED.available_at
           OR observations.source_snapshot_id IS DISTINCT FROM EXCLUDED.source_snapshot_id
        RETURNING (xmax = 0) AS inserted
        """;

    private const string AsOfSql = """
        SELECT observed_at, available_at, vintage_id, value, source_snapshot_id
        FROM (
            SELECT DISTINCT ON (observed_at)
                   observed_at, available_at, vintage_id, value, source_snapshot_id
            FROM observations
            WHERE tenant_id = @tenant_id
              AND instrument_id = @instrument_id
              AND (@from IS NULL OR observed_at >= @from)
              AND (@to IS NULL OR observed_at <= @to)
              AND available_at <= @as_of
            ORDER BY observed_at, available_at DESC, vintage_id DESC
        ) AS asof
        ORDER BY observed_at
        """;

    private readonly MarketMindDbContext _db;
    private readonly ITenantContext _tenant;

    public PostgreSqlObservationStore(MarketMindDbContext db, ITenantContext tenant)
    {
        _db = db;
        _tenant = tenant;
    }

    public async Task<ObservationWriteResult> UpsertBatchAsync(
        IReadOnlyList<Observation> observations,
        CancellationToken cancellationToken)
    {
        if (observations.Count == 0)
        {
            return new ObservationWriteResult(0, 0, 0);
        }

        var tenantId = _tenant.TenantId;
        var seenKeys = new HashSet<(Guid, DateTimeOffset, Guid)>();
        foreach (var observation in observations)
        {
            if (!string.Equals(observation.TenantId, tenantId, StringComparison.Ordinal))
            {
                throw new ValidationException("Observation tenant does not match the current tenant scope.");
            }

            if (!seenKeys.Add((observation.InstrumentId, observation.ObservedAt, observation.VintageId)))
            {
                throw new ValidationException("The batch contains duplicate (instrument, observedAt, vintageId) keys.");
            }
        }

        var (connection, shouldClose) = await OpenConnectionAsync(cancellationToken);
        try
        {
            var transaction = CurrentTransaction();
            await ValidateOwnershipAsync(connection, transaction, observations, tenantId, cancellationToken);

            await using var command = new NpgsqlCommand(UpsertSql, connection, transaction);
            command.Parameters.Add(new NpgsqlParameter("tenant_id", NpgsqlDbType.Text) { Value = tenantId });
            command.Parameters.AddWithValue("instrument_ids", observations.Select(o => o.InstrumentId).ToArray());
            command.Parameters.AddWithValue("observed_ats", observations.Select(o => o.ObservedAt).ToArray());
            command.Parameters.AddWithValue("vintage_ids", observations.Select(o => o.VintageId).ToArray());
            command.Parameters.AddWithValue("values", observations.Select(o => o.Value).ToArray());
            command.Parameters.AddWithValue("available_ats", observations.Select(o => o.AvailableAt).ToArray());
            command.Parameters.AddWithValue("source_snapshot_ids", observations.Select(o => o.SourceSnapshotId).ToArray());

            var inserted = 0;
            var updated = 0;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                if (reader.GetBoolean(0))
                {
                    inserted++;
                }
                else
                {
                    updated++;
                }
            }

            var unchanged = observations.Count - inserted - updated;
            return new ObservationWriteResult(inserted, updated, unchanged);
        }
        finally
        {
            if (shouldClose)
            {
                await connection.CloseAsync();
            }
        }
    }

    public async Task<IReadOnlyList<Observation>> GetAsOfAsync(
        Guid instrumentId,
        DateTimeOffset? from,
        DateTimeOffset? to,
        DateTimeOffset asOf,
        CancellationToken cancellationToken)
    {
        var tenantId = _tenant.TenantId;
        var normalizedAsOf = asOf.ToUniversalTime();
        var (connection, shouldClose) = await OpenConnectionAsync(cancellationToken);
        try
        {
            await using var command = new NpgsqlCommand(AsOfSql, connection, CurrentTransaction());
            command.Parameters.Add(new NpgsqlParameter("tenant_id", NpgsqlDbType.Text) { Value = tenantId });
            command.Parameters.Add(new NpgsqlParameter("instrument_id", NpgsqlDbType.Uuid) { Value = instrumentId });
            command.Parameters.Add(new NpgsqlParameter("from", NpgsqlDbType.TimestampTz)
            {
                Value = from is null ? DBNull.Value : from.Value.ToUniversalTime(),
            });
            command.Parameters.Add(new NpgsqlParameter("to", NpgsqlDbType.TimestampTz)
            {
                Value = to is null ? DBNull.Value : to.Value.ToUniversalTime(),
            });
            command.Parameters.Add(new NpgsqlParameter("as_of", NpgsqlDbType.TimestampTz) { Value = normalizedAsOf });

            var results = new List<Observation>();
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var observedAt = reader.GetFieldValue<DateTimeOffset>(0);
                var availableAt = reader.GetFieldValue<DateTimeOffset>(1);
                var vintageId = reader.GetGuid(2);
                var value = reader.GetDecimal(3);
                var snapshotId = reader.GetGuid(4);
                results.Add(Observation.Create(
                    tenantId,
                    instrumentId,
                    observedAt,
                    vintageId,
                    value,
                    availableAt,
                    snapshotId));
            }

            return results;
        }
        finally
        {
            if (shouldClose)
            {
                await connection.CloseAsync();
            }
        }
    }

    private static async Task ValidateOwnershipAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction? transaction,
        IReadOnlyList<Observation> observations,
        string tenantId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT (SELECT count(*)::int FROM instruments WHERE tenant_id = @tenant_id AND id = ANY(@instrument_ids)),
                   (SELECT count(*)::int FROM source_snapshots WHERE tenant_id = @tenant_id AND id = ANY(@snapshot_ids))
            """;
        var instrumentIds = observations.Select(o => o.InstrumentId).Distinct().ToArray();
        var snapshotIds = observations.Select(o => o.SourceSnapshotId).Distinct().ToArray();
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.Add(new NpgsqlParameter("tenant_id", NpgsqlDbType.Text) { Value = tenantId });
        command.Parameters.AddWithValue("instrument_ids", instrumentIds);
        command.Parameters.AddWithValue("snapshot_ids", snapshotIds);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        if (reader.GetInt32(0) != instrumentIds.Length || reader.GetInt32(1) != snapshotIds.Length)
        {
            throw new ValidationException("Observation references an instrument or snapshot outside the current tenant scope.");
        }
    }

    private async Task<(NpgsqlConnection Connection, bool ShouldClose)> OpenConnectionAsync(CancellationToken cancellationToken)
    {
        if (_db.Database.GetDbConnection() is not NpgsqlConnection connection)
        {
            throw new InvalidOperationException("The configured persistence provider is not PostgreSQL.");
        }

        var shouldClose = connection.State != ConnectionState.Open;
        if (shouldClose)
        {
            await connection.OpenAsync(cancellationToken);
        }

        return (connection, shouldClose);
    }

    private NpgsqlTransaction? CurrentTransaction()
    {
        var current = _db.Database.CurrentTransaction;
        if (current is null)
        {
            return null;
        }

        return current.GetDbTransaction() as NpgsqlTransaction
            ?? throw new InvalidOperationException("The active transaction is not a PostgreSQL transaction.");
    }
}
