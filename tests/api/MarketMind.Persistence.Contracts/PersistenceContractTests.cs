using MarketMind.Application.Common;
using MarketMind.Application.Contracts.Persistence;
using MarketMind.Domain.Analytics;
using MarketMind.Domain.Ingestion;
using Xunit;

namespace MarketMind.Persistence.Contracts;

public abstract partial class PersistenceContractTests
{
    [ContractFact]
    public async Task Capabilities_report_provider_schema_version_and_readiness()
    {
        var tenant = NewTenant();
        await using var session = await OpenSessionAsync(tenant);
        var capabilities = session.Get<IDatabaseCapabilities>();
        var current = capabilities.Current;

        Assert.Equal("PostgreSql", current.ProviderName);
        Assert.True(current.CapabilityVersion >= 1);
        Assert.False(string.IsNullOrWhiteSpace(current.SchemaVersion));
        Assert.True(current.Transactions);
        Assert.True(current.AsOfVintageQueries);
        Assert.True(current.DecimalExactness);
        Assert.True(current.UtcInstants);
        Assert.True(current.ConcurrencyTokens);
        Assert.True(current.BulkUpsert);
        Assert.True(current.TimeSeriesAggregation);

        var requirements = new PersistenceRequirements(
            ["Transactions", "AsOfVintageQueries", "DecimalExactness", "UtcInstants", "ConcurrencyTokens", "BulkUpsert", "TimeSeriesAggregation"],
            RequireVectorSearch: false);
        var report = await capabilities.ValidateReadinessAsync(requirements, CancellationToken.None);
        Assert.True(report.IsReady, string.Join("; ", report.Details.Concat(report.MissingRequiredCapabilities)));
        Assert.Equal(current.ProviderName, report.ProviderName);
        Assert.Equal(current.SchemaVersion, report.SchemaVersion);

        var vectorRequired = new PersistenceRequirements([], RequireVectorSearch: true);
        var failing = await capabilities.ValidateReadinessAsync(vectorRequired, CancellationToken.None);
        Assert.False(failing.IsReady);
        Assert.Contains("VectorSearch", failing.MissingRequiredCapabilities);

        var unknownCapability = new PersistenceRequirements(["MadeUpCapability"], RequireVectorSearch: false);
        var unknownReport = await capabilities.ValidateReadinessAsync(unknownCapability, CancellationToken.None);
        Assert.False(unknownReport.IsReady);
        Assert.Contains("MadeUpCapability", unknownReport.MissingRequiredCapabilities);
    }

    [ContractFact]
    public async Task Unsupported_capabilities_fail_closed()
    {
        var tenant = NewTenant();
        await using var session = await OpenSessionAsync(tenant);
        var current = session.Get<IDatabaseCapabilities>().Current;

        Assert.False(current.ResearchDocumentStorage);
        Assert.False(current.ForecastRunStorage);
        Assert.False(current.VectorSearch);

        await Assert.ThrowsAnyAsync<NotSupportedException>(() =>
            session.Get<IResearchDocumentRepository>().GetByIdAsync(Guid.NewGuid(), CancellationToken.None));
        await Assert.ThrowsAnyAsync<NotSupportedException>(() =>
            session.Get<IForecastRunRepository>().GetByIdAsync(Guid.NewGuid(), CancellationToken.None));
        await Assert.ThrowsAnyAsync<NotSupportedException>(() =>
            session.Get<IVectorIndex>().SearchAsync([0.1f, 0.2f], Utc(2026, 1, 1), 5, CancellationToken.None));
    }

    [ContractFact]
    public async Task Rollback_discards_uncommitted_work()
    {
        var tenant = NewTenant();
        await using var session = await OpenSessionAsync(tenant);
        var instrument = NewInstrument(tenant, "ROLLBACK");
        var repository = session.Get<IInstrumentRepository>();
        var unitOfWork = session.Get<IUnitOfWork>();

        await using (var transaction = await unitOfWork.BeginTransactionAsync(CancellationToken.None))
        {
            await repository.AddAsync(instrument, CancellationToken.None);
            Assert.NotNull(await repository.GetByIdAsync(instrument.Id, CancellationToken.None));
            await transaction.RollbackAsync(CancellationToken.None);
        }

        Assert.Null(await repository.GetByIdAsync(instrument.Id, CancellationToken.None));

        await using var freshSession = await OpenSessionAsync(tenant);
        Assert.Null(await freshSession.Get<IInstrumentRepository>().GetByIdAsync(instrument.Id, CancellationToken.None));
    }

    [ContractFact]
    public async Task Commit_is_visible_to_a_new_session()
    {
        var tenant = NewTenant();
        var instrument = NewInstrument(tenant, "COMMIT");
        await using var session = await OpenSessionAsync(tenant);
        await using var secondSession = await OpenSessionAsync(tenant);
        var repository = session.Get<IInstrumentRepository>();
        var unitOfWork = session.Get<IUnitOfWork>();
        await using (var transaction = await unitOfWork.BeginTransactionAsync(CancellationToken.None))
        {
            await repository.AddAsync(instrument, CancellationToken.None);
            await transaction.CommitAsync(CancellationToken.None);
        }

        var loaded = await secondSession.Get<IInstrumentRepository>().GetByIdAsync(instrument.Id, CancellationToken.None);
        Assert.NotNull(loaded);
        Assert.Equal(instrument.SourceSeriesId, loaded!.SourceSeriesId);
        Assert.Equal(0, loaded.RowVersion);
    }

    [ContractFact]
    public async Task Cancellation_is_observed_by_repositories()
    {
        var tenant = NewTenant();
        await using var session = await OpenSessionAsync(tenant);
        var (instrument, snapshot) = await SeedInstrumentAndSnapshotAsync(session, "CANCEL");
        var observations = session.Get<IObservationStore>();
        var observation = NewObservation(tenant, instrument.Id, snapshot.Id, UtcDate(2026, 1, 5), Guid.NewGuid(), 70.10m, Utc(2026, 1, 6));

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            observations.UpsertBatchAsync([observation], cts.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            observations.GetAsOfAsync(instrument.Id, null, null, Utc(2026, 2, 1), cts.Token));
    }

    [ContractFact]
    public async Task Concurrency_token_rejects_a_stale_update()
    {
        var tenant = NewTenant();
        await using var session = await OpenSessionAsync(tenant);
        var instrument = NewInstrument(tenant, "CONCURRENCY");
        await session.Get<IInstrumentRepository>().AddAsync(instrument, CancellationToken.None);

        await using var secondSession = await OpenSessionAsync(tenant);
        var firstReader = session.Get<IInstrumentRepository>();
        var secondReader = secondSession.Get<IInstrumentRepository>();

        var first = await firstReader.GetByIdAsync(instrument.Id, CancellationToken.None);
        var second = await secondReader.GetByIdAsync(instrument.Id, CancellationToken.None);
        Assert.NotNull(first);
        Assert.NotNull(second);

        first!.UpdateMetadata("WTI Crude Oil v2", first.Unit, first.Currency, first.Frequency, first.Timezone, first.IsSimulated, first.DataLabel);
        await firstReader.UpdateAsync(first, expectedRowVersion: 0, CancellationToken.None);

        second!.UpdateMetadata("Stale write", second.Unit, second.Currency, second.Frequency, second.Timezone, second.IsSimulated, second.DataLabel);
        await Assert.ThrowsAsync<ConcurrencyConflictException>(() =>
            secondReader.UpdateAsync(second, expectedRowVersion: 0, CancellationToken.None));

        var reloaded = await secondReader.GetByIdAsync(instrument.Id, CancellationToken.None);
        Assert.Equal("WTI Crude Oil v2", reloaded!.Commodity);
        Assert.Equal(1, reloaded.RowVersion);
    }

    [ContractFact]
    public async Task Pagination_returns_stable_ordered_slices()
    {
        var tenant = NewTenant();
        await using var session = await OpenSessionAsync(tenant);
        var repository = session.Get<IInstrumentRepository>();
        foreach (var suffix in new[] { "P3", "P1", "P5", "P2", "P4" })
        {
            await repository.AddAsync(NewInstrument(tenant, suffix), CancellationToken.None);
        }

        var page1 = await repository.ListAsync(0, 2, CancellationToken.None);
        var page2 = await repository.ListAsync(2, 2, CancellationToken.None);
        var page3 = await repository.ListAsync(4, 2, CancellationToken.None);

        Assert.Equal(["SERIES-P1", "SERIES-P2"], page1.Select(i => i.SourceSeriesId));
        Assert.Equal(["SERIES-P3", "SERIES-P4"], page2.Select(i => i.SourceSeriesId));
        Assert.Equal(["SERIES-P5"], page3.Select(i => i.SourceSeriesId));

        var all = page1.Concat(page2).Concat(page3).Select(i => i.Id).ToList();
        Assert.Equal(5, all.Distinct().Count());

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => repository.ListAsync(-1, 2, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => repository.ListAsync(0, 0, CancellationToken.None));
    }

    [ContractFact]
    public async Task Nulls_and_optional_fields_are_preserved()
    {
        var tenant = NewTenant();
        await using var session = await OpenSessionAsync(tenant);
        var instrument = NewInstrument(tenant, "NULLS");
        var snapshot = NewSnapshot(tenant, $"nulls-{tenant}", licenseNote: null);
        await session.Get<IInstrumentRepository>().AddAsync(instrument, CancellationToken.None);
        await session.Get<ISourceSnapshotStore>().AddAsync(snapshot, CancellationToken.None);

        var loadedSnapshot = await session.Get<ISourceSnapshotStore>().GetByIdAsync(snapshot.Id, CancellationToken.None);
        Assert.NotNull(loadedSnapshot);
        Assert.Null(loadedSnapshot!.LicenseNote);
        Assert.Equal(snapshot.ChecksumSha256, loadedSnapshot.ChecksumSha256);

        var observations = await session.Get<IObservationStore>().GetAsOfAsync(
            instrument.Id, null, null, Utc(2026, 2, 1), CancellationToken.None);
        Assert.NotNull(observations);
        Assert.Empty(observations);
    }

    [ContractFact]
    public async Task Decimal_values_round_trip_exactly()
    {
        var tenant = NewTenant();
        await using var session = await OpenSessionAsync(tenant);
        var (instrument, snapshot) = await SeedInstrumentAndSnapshotAsync(session, "DECIMAL");
        var vintage = Guid.NewGuid();
        var availableAt = Utc(2026, 2, 1);
        var batch = new[]
        {
            NewObservation(tenant, instrument.Id, snapshot.Id, UtcDate(2026, 1, 5), vintage, 1234567890.123456m, availableAt),
            NewObservation(tenant, instrument.Id, snapshot.Id, UtcDate(2026, 1, 6), vintage, 0.000001m, availableAt),
            NewObservation(tenant, instrument.Id, snapshot.Id, UtcDate(2026, 1, 7), vintage, 72.345678m, availableAt),
        };

        var result = await session.Get<IObservationStore>().UpsertBatchAsync(batch, CancellationToken.None);
        Assert.Equal(3, result.Inserted);

        var loaded = await session.Get<IObservationStore>().GetAsOfAsync(
            instrument.Id, null, null, Utc(2026, 2, 2), CancellationToken.None);
        Assert.Equal(3, loaded.Count);
        Assert.Equal(1234567890.123456m, loaded[0].Value);
        Assert.Equal(0.000001m, loaded[1].Value);
        Assert.Equal(72.345678m, loaded[2].Value);
    }

    [ContractFact]
    public async Task Utc_instants_are_normalized_and_compared_in_utc()
    {
        var tenant = NewTenant();
        await using var session = await OpenSessionAsync(tenant);
        var (instrument, snapshot) = await SeedInstrumentAndSnapshotAsync(session, "UTC");
        var vintage = Guid.NewGuid();
        // 10:30 at +02:00 is 08:30 UTC.
        var availableWithOffset = new DateTimeOffset(2026, 1, 6, 10, 30, 0, TimeSpan.FromHours(2));
        var observation = NewObservation(
            tenant, instrument.Id, snapshot.Id, UtcDate(2026, 1, 5), vintage, 70.50m, availableWithOffset);

        await session.Get<IObservationStore>().UpsertBatchAsync([observation], CancellationToken.None);

        var asOfBefore = new DateTimeOffset(2026, 1, 6, 10, 29, 0, TimeSpan.FromHours(2)); // 08:29 UTC
        var asOfAfter = new DateTimeOffset(2026, 1, 6, 10, 30, 0, TimeSpan.FromHours(2)); // 08:30 UTC
        var store = session.Get<IObservationStore>();

        Assert.Empty(await store.GetAsOfAsync(instrument.Id, null, null, asOfBefore, CancellationToken.None));

        var loaded = await store.GetAsOfAsync(instrument.Id, null, null, asOfAfter, CancellationToken.None);
        Assert.Single(loaded);
        Assert.Equal(UtcDate(2026, 1, 5), loaded[0].ObservedAt);
        Assert.Equal(TimeSpan.Zero, loaded[0].ObservedAt.Offset);
        Assert.Equal(new DateTimeOffset(2026, 1, 6, 8, 30, 0, TimeSpan.Zero), loaded[0].AvailableAt);
        Assert.Equal(TimeSpan.Zero, loaded[0].AvailableAt.Offset);
    }

    [ContractFact]
    public async Task Uniqueness_constraints_are_per_tenant()
    {
        var tenant = NewTenant();
        await using var session = await OpenSessionAsync(tenant);
        var repository = session.Get<IInstrumentRepository>();
        var snapshotStore = session.Get<ISourceSnapshotStore>();

        var instrument = NewInstrument(tenant, "UNIQUE");
        await repository.AddAsync(instrument, CancellationToken.None);
        var duplicateInstrument = NewInstrument(tenant, "UNIQUE");
        await Assert.ThrowsAsync<DuplicateEntityException>(() =>
            repository.AddAsync(duplicateInstrument, CancellationToken.None));

        var snapshot = NewSnapshot(tenant, $"unique-{tenant}");
        await snapshotStore.AddAsync(snapshot, CancellationToken.None);
        var duplicateSnapshot = NewSnapshot(tenant, $"unique-{tenant}");
        await Assert.ThrowsAsync<DuplicateEntityException>(() =>
            snapshotStore.AddAsync(duplicateSnapshot, CancellationToken.None));

        var loaded = await repository.GetBySourceAsync("synthetic-wti", "SERIES-UNIQUE", CancellationToken.None);
        Assert.Equal(instrument.Id, loaded!.Id);
    }

    [ContractFact]
    public async Task Duplicate_ingestion_is_idempotent_and_reports_counts()
    {
        var tenant = NewTenant();
        await using var session = await OpenSessionAsync(tenant);
        var (instrument, snapshot) = await SeedInstrumentAndSnapshotAsync(session, "IDEMPOTENT");
        var store = session.Get<IObservationStore>();
        var vintage = Guid.NewGuid();
        var availableAt = Utc(2026, 2, 1);
        var batch = new[]
        {
            NewObservation(tenant, instrument.Id, snapshot.Id, UtcDate(2026, 1, 5), vintage, 70.10m, availableAt),
            NewObservation(tenant, instrument.Id, snapshot.Id, UtcDate(2026, 1, 6), vintage, 71.20m, availableAt),
            NewObservation(tenant, instrument.Id, snapshot.Id, UtcDate(2026, 1, 7), vintage, 72.30m, availableAt),
        };

        var first = await store.UpsertBatchAsync(batch, CancellationToken.None);
        Assert.Equal((3, 0, 0, 3), (first.Inserted, first.Updated, first.Unchanged, first.Total));

        var second = await store.UpsertBatchAsync(batch, CancellationToken.None);
        Assert.Equal((0, 0, 3, 3), (second.Inserted, second.Updated, second.Unchanged, second.Total));

        var revised = new[]
        {
            NewObservation(tenant, instrument.Id, snapshot.Id, UtcDate(2026, 1, 6), vintage, 71.99m, availableAt),
        };
        var third = await store.UpsertBatchAsync(revised, CancellationToken.None);
        Assert.Equal((0, 1, 0, 1), (third.Inserted, third.Updated, third.Unchanged, third.Total));

        var loaded = await store.GetAsOfAsync(instrument.Id, null, null, Utc(2026, 2, 2), CancellationToken.None);
        Assert.Equal(3, loaded.Count);
        Assert.Equal(71.99m, loaded[1].Value);

        await Assert.ThrowsAsync<ValidationException>(() =>
            store.UpsertBatchAsync([batch[0], batch[0]], CancellationToken.None));
    }

    [ContractFact]
    public async Task As_of_query_selects_latest_vintage_available_by_cutoff()
    {
        var tenant = NewTenant();
        await using var session = await OpenSessionAsync(tenant);
        var (instrument, snapshot1) = await SeedInstrumentAndSnapshotAsync(session, "ASOF");
        var snapshot2 = NewSnapshot(tenant, $"asof-2-{tenant}", Utc(2026, 1, 29));
        await session.Get<ISourceSnapshotStore>().AddAsync(snapshot2, CancellationToken.None);
        var store = session.Get<IObservationStore>();

        var v1 = Guid.Parse("11111111-1111-5111-8111-111111111111");
        var v2 = Guid.Parse("22222222-2222-5222-8222-222222222222");
        var v3 = Guid.Parse("33333333-3333-5333-8333-333333333333");
        var t1 = new DateTimeOffset(2026, 1, 5, 0, 0, 0, TimeSpan.Zero);
        var t2 = new DateTimeOffset(2026, 1, 6, 0, 0, 0, TimeSpan.Zero);
        var t3 = new DateTimeOffset(2026, 1, 7, 0, 0, 0, TimeSpan.Zero);

        var rows = new List<Domain.Observations.Observation>();
        var versions = new (Guid Vintage, DateTimeOffset Available, decimal BaseValue, Guid Snapshot)[]
        {
            (v1, Utc(2026, 1, 10), 70m, snapshot1.Id),
            (v2, Utc(2026, 1, 20), 75m, snapshot1.Id),
            (v3, Utc(2026, 1, 30), 80m, snapshot2.Id),
        };
        foreach (var version in versions)
        {
            rows.Add(NewObservation(tenant, instrument.Id, version.Snapshot, t1, version.Vintage, version.BaseValue, version.Available));
            rows.Add(NewObservation(tenant, instrument.Id, version.Snapshot, t2, version.Vintage, version.BaseValue + 1m, version.Available));
            rows.Add(NewObservation(tenant, instrument.Id, version.Snapshot, t3, version.Vintage, version.BaseValue + 2m, version.Available));
        }

        // Tie-break fixture: same observed date and availability, higher VintageId wins.
        var tieA = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var tieB = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var tieDate = UtcDate(2026, 1, 12);
        rows.Add(NewObservation(tenant, instrument.Id, snapshot1.Id, tieDate, tieA, 60m, Utc(2026, 1, 15)));
        rows.Add(NewObservation(tenant, instrument.Id, snapshot1.Id, tieDate, tieB, 65m, Utc(2026, 1, 15)));

        var upsert = await store.UpsertBatchAsync(rows, CancellationToken.None);
        Assert.Equal(rows.Count, upsert.Inserted);

        Assert.Empty(await store.GetAsOfAsync(instrument.Id, null, null, Utc(2026, 1, 9, 23, 59), CancellationToken.None));

        var atJan15 = await store.GetAsOfAsync(instrument.Id, null, null, Utc(2026, 1, 15), CancellationToken.None);
        Assert.Equal([70m, 71m, 72m, 65m], atJan15.Select(o => o.Value));
        Assert.Equal([v1, v1, v1, tieB], atJan15.Select(o => o.VintageId));

        var atJan20 = await store.GetAsOfAsync(instrument.Id, null, null, Utc(2026, 1, 20), CancellationToken.None);
        Assert.Equal([75m, 76m, 77m, 65m], atJan20.Select(o => o.Value));

        var atJan29 = await store.GetAsOfAsync(instrument.Id, null, null, Utc(2026, 1, 29, 23, 59), CancellationToken.None);
        Assert.Equal([75m, 76m, 77m, 65m], atJan29.Select(o => o.Value));

        var atJan30 = await store.GetAsOfAsync(instrument.Id, null, null, Utc(2026, 1, 30), CancellationToken.None);
        Assert.Equal([80m, 81m, 82m, 65m], atJan30.Select(o => o.Value));
        Assert.Equal([v3, v3, v3, tieB], atJan30.Select(o => o.VintageId));

        var range = await store.GetAsOfAsync(instrument.Id, t2, t2, Utc(2026, 1, 29, 23, 59), CancellationToken.None);
        Assert.Single(range);
        Assert.Equal(t2, range[0].ObservedAt);
        Assert.Equal(76m, range[0].Value);
    }

    [ContractFact]
    public async Task Tenant_isolation_hides_other_tenants_rows_and_blocks_cross_tenant_writes()
    {
        var tenantA = NewTenant();
        var tenantB = NewTenant();

        await using var sessionA = await OpenSessionAsync(tenantA);
        var (instrumentA, snapshotA) = await SeedInstrumentAndSnapshotAsync(sessionA, "TENANT");
        var storeA = sessionA.Get<IObservationStore>();
        await storeA.UpsertBatchAsync(
            [NewObservation(tenantA, instrumentA.Id, snapshotA.Id, UtcDate(2026, 1, 5), Guid.NewGuid(), 70m, Utc(2026, 2, 1))],
            CancellationToken.None);

        var runA = AnalysisRun.Create(
            Guid.NewGuid(), tenantA, instrumentA.Id, "robust-zscore-mad-returns-v1", "rolling-mad-v1.0.0",
            "{\"rollingWindow\":20}", Utc(2026, 2, 1), Utc(2026, 2, 1), 1, 1, "{\"points\":[]}", "SIMULATED DATA");
        var anomalyA = Anomaly.Create(
            Guid.NewGuid(), tenantA, runA.Id, instrumentA.Id, UtcDate(2026, 1, 5), "robust-zscore-mad-returns-v1", 8.5, 3.5,
            "rolling-mad-v1.0.0", "Synthetic anomaly.");
        await sessionA.Get<IAnalysisRunRepository>().AddAsync(runA, [anomalyA], CancellationToken.None);

        var ingestionRunA = IngestionRun.CreateQueued(Guid.NewGuid(), tenantA, "synthetic-wti", ["SYN-WTI-DAILY"], Utc(2026, 2, 1));
        await sessionA.Get<IIngestionRunRepository>().AddAsync(ingestionRunA, CancellationToken.None);

        await using var sessionB = await OpenSessionAsync(tenantB);
        Assert.Null(await sessionB.Get<IInstrumentRepository>().GetByIdAsync(instrumentA.Id, CancellationToken.None));
        Assert.Null(await sessionB.Get<IInstrumentRepository>().GetBySourceAsync("synthetic-wti", "SERIES-TENANT", CancellationToken.None));
        Assert.Empty(await sessionB.Get<IInstrumentRepository>().ListAsync(0, 50, CancellationToken.None));
        Assert.Empty(await sessionB.Get<IObservationStore>().GetAsOfAsync(instrumentA.Id, null, null, Utc(2026, 2, 2), CancellationToken.None));
        Assert.Null(await sessionB.Get<IAnalysisRunRepository>().GetLatestAsync(instrumentA.Id, "robust-zscore-mad-returns-v1", CancellationToken.None));
        Assert.Null(await sessionB.Get<IIngestionRunRepository>().GetByIdAsync(ingestionRunA.Id, CancellationToken.None));
        Assert.Empty(await sessionB.Get<ITimeSeriesAnalytics>().AggregateAsOfAsync(
            new TimeSeriesAggregationQuery(instrumentA.Id, null, null, Utc(2026, 2, 2), TimeBucketFrequency.Daily),
            CancellationToken.None));

        // Cross-tenant references are rejected.
        var crossTenantObservation = NewObservation(tenantB, instrumentA.Id, snapshotA.Id, UtcDate(2026, 1, 6), Guid.NewGuid(), 71m, Utc(2026, 2, 2));
        await Assert.ThrowsAsync<ValidationException>(() =>
            sessionB.Get<IObservationStore>().UpsertBatchAsync([crossTenantObservation], CancellationToken.None));

        var crossTenantRun = AnalysisRun.Create(
            Guid.NewGuid(), tenantB, instrumentA.Id, "robust-zscore-mad-returns-v1", "rolling-mad-v1.0.0",
            "{}", Utc(2026, 2, 2), Utc(2026, 2, 2), 1, 0, "{}", "SIMULATED DATA");
        await Assert.ThrowsAsync<ValidationException>(() =>
            sessionB.Get<IAnalysisRunRepository>().AddAsync(crossTenantRun, [], CancellationToken.None));

        // The same source/series identity is allowed in another tenant.
        var instrumentB = NewInstrument(tenantB, "TENANT");
        var snapshotB = NewSnapshot(tenantB, $"tenant-b-{tenantB}");
        await sessionB.Get<IInstrumentRepository>().AddAsync(instrumentB, CancellationToken.None);
        await sessionB.Get<ISourceSnapshotStore>().AddAsync(snapshotB, CancellationToken.None);
        var loadedB = await sessionB.Get<IInstrumentRepository>().GetByIdAsync(instrumentB.Id, CancellationToken.None);
        Assert.NotNull(loadedB);
        Assert.Equal(tenantB, loadedB!.TenantId);
    }
}
