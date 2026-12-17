using System.Data;
using MarketMind.Application.Common;
using MarketMind.Application.Contracts.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using NpgsqlTypes;

namespace MarketMind.Persistence.PostgreSql.Repositories;

/// <summary>
/// As-of time bucketing in PostgreSQL. UTC bucket boundaries are explicit:
/// day = 00:00 UTC, week = Monday 00:00 UTC (ISO week), month = first day 00:00 UTC.
/// Missing buckets are omitted (no filling). Closing value is the last
/// observation in the bucket; ties are impossible because observed_at is unique per as-of row.
/// </summary>
internal sealed class PostgreSqlTimeSeriesAnalytics : ITimeSeriesAnalytics
{
    private const string AggregateSql = """
        SELECT date_trunc(@bucket_unit, observed_at AT TIME ZONE 'UTC') AT TIME ZONE 'UTC' AS bucket_start,
               (array_agg(value ORDER BY observed_at DESC))[1] AS closing_value,
               count(*)::int AS observation_count,
               max(available_at) AS latest_available_at,
               (array_agg(vintage_id ORDER BY observed_at DESC, available_at DESC, vintage_id DESC))[1] AS closing_vintage_id
        FROM (
            SELECT DISTINCT ON (observed_at)
                   observed_at, value, available_at, vintage_id
            FROM observations
            WHERE tenant_id = @tenant_id
              AND instrument_id = @instrument_id
              AND (@from IS NULL OR observed_at >= @from)
              AND (@to IS NULL OR observed_at <= @to)
              AND available_at <= @as_of
            ORDER BY observed_at, available_at DESC, vintage_id DESC
        ) AS asof
        GROUP BY 1
        ORDER BY 1
        """;

    private readonly MarketMindDbContext _db;
    private readonly ITenantContext _tenant;

    public PostgreSqlTimeSeriesAnalytics(MarketMindDbContext db, ITenantContext tenant)
    {
        _db = db;
        _tenant = tenant;
    }

    public async Task<IReadOnlyList<TimeSeriesBucket>> AggregateAsOfAsync(
        TimeSeriesAggregationQuery query,
        CancellationToken cancellationToken)
    {
        if (query.MissingValuePolicy != MissingValuePolicy.OmitMissingBuckets)
        {
            throw new NotSupportedFeatureException("Unsupported missing value policy.");
        }

        var bucketUnit = query.Frequency switch
        {
            TimeBucketFrequency.Daily => "day",
            TimeBucketFrequency.Weekly => "week",
            TimeBucketFrequency.Monthly => "month",
            _ => throw new ArgumentOutOfRangeException(nameof(query), "Unsupported bucket frequency."),
        };

        if (_db.Database.GetDbConnection() is not NpgsqlConnection connection)
        {
            throw new InvalidOperationException("The configured persistence provider is not PostgreSQL.");
        }

        var shouldClose = connection.State != ConnectionState.Open;
        if (shouldClose)
        {
            await connection.OpenAsync(cancellationToken);
        }

        try
        {
            var current = _db.Database.CurrentTransaction?.GetDbTransaction() as NpgsqlTransaction;
            await using var command = new NpgsqlCommand(AggregateSql, connection, current);
            command.Parameters.Add(new NpgsqlParameter("tenant_id", NpgsqlDbType.Text) { Value = _tenant.TenantId });
            command.Parameters.Add(new NpgsqlParameter("instrument_id", NpgsqlDbType.Uuid) { Value = query.InstrumentId });
            command.Parameters.Add(new NpgsqlParameter("from", NpgsqlDbType.TimestampTz)
            {
                Value = query.From is null ? DBNull.Value : query.From.Value.ToUniversalTime(),
            });
            command.Parameters.Add(new NpgsqlParameter("to", NpgsqlDbType.TimestampTz)
            {
                Value = query.To is null ? DBNull.Value : query.To.Value.ToUniversalTime(),
            });
            command.Parameters.Add(new NpgsqlParameter("as_of", NpgsqlDbType.TimestampTz)
            {
                Value = query.AsOf.ToUniversalTime(),
            });
            command.Parameters.Add(new NpgsqlParameter("bucket_unit", NpgsqlDbType.Text) { Value = bucketUnit });

            var results = new List<TimeSeriesBucket>();
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                results.Add(new TimeSeriesBucket(
                    reader.GetFieldValue<DateTimeOffset>(0),
                    reader.GetDecimal(1),
                    reader.GetInt32(2),
                    reader.GetFieldValue<DateTimeOffset>(3),
                    reader.GetGuid(4)));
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
}
