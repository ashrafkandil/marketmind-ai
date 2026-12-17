using MarketMind.Api.BackgroundServices;
using MarketMind.Api.Composition;
using MarketMind.Api.Configuration;
using MarketMind.Api.Endpoints;
using MarketMind.Api.Http;
using MarketMind.Application.Contracts.Analytics;
using MarketMind.Application.Contracts.Ingestion;
using MarketMind.Application.Contracts.Persistence;
using MarketMind.Application.Serialization;
using MarketMind.Application.UseCases.Ingestion;
using MarketMind.Application.UseCases.Queries;
using MarketMind.Infrastructure.AI;
using MarketMind.Infrastructure.DependencyInjection;
using MarketMind.Infrastructure.Ingestion;

var builder = WebApplication.CreateBuilder(args);

var persistenceOptions = builder.Configuration.GetSection("Persistence").Get<PersistenceOptions>() ?? new PersistenceOptions();
var envConnection = Environment.GetEnvironmentVariable("MARKETMIND_DB_CONNECTION");
if (!string.IsNullOrWhiteSpace(envConnection))
{
    persistenceOptions.ConnectionString = envConnection;
}

var aiOptions = builder.Configuration.GetSection("Ai").Get<AiOptions>() ?? new AiOptions();
var envAiBaseUrl = Environment.GetEnvironmentVariable("MARKETMIND_AI_BASEURL");
if (!string.IsNullOrWhiteSpace(envAiBaseUrl))
{
    aiOptions.BaseUrl = envAiBaseUrl;
}
aiOptions.ServiceToken = Environment.GetEnvironmentVariable("MARKETMIND_AI_TOKEN") ?? string.Empty;

var securityOptions = new SecurityOptions
{
    AdminApiKey = Environment.GetEnvironmentVariable("MARKETMIND_ADMIN_KEY") ?? string.Empty,
};

var ingestionOptions = builder.Configuration.GetSection(IngestionOptions.SectionName).Get<IngestionOptions>() ?? new IngestionOptions();
var workspaceRoot = WorkspaceLocator.Resolve(builder.Configuration, builder.Environment.ContentRootPath);

builder.Services.AddSingleton(persistenceOptions);
builder.Services.AddSingleton(aiOptions);
builder.Services.AddSingleton(securityOptions);
builder.Services.AddSingleton(new PersistenceRequirements(persistenceOptions.RequiredCapabilities, persistenceOptions.RequireVectorSearch));
builder.Services.AddSingleton(new QueryOptions(persistenceOptions.StaleAfterHours));
builder.Services.AddSingleton(new AnalyticsDefaults(
    aiOptions.RollingWindow,
    aiOptions.BaselineWindow,
    aiOptions.Threshold,
    aiOptions.MinBaselineObservations));
builder.Services.AddSingleton(new AdminKeyValidator(securityOptions.AdminApiKey));
builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddConfiguredPersistence(persistenceOptions);
builder.Services.AddMarketMindInfrastructure(
    ingestionOptions,
    workspaceRoot,
    new AiClientOptions(aiOptions.BaseUrl, aiOptions.ServiceToken, aiOptions.TimeoutSeconds));

builder.Services.AddScoped<IngestionProcessor>();
builder.Services.AddScoped<SeriesQueryService>();
builder.Services.AddSingleton<IIngestionJobQueue, IngestionJobQueue>();
builder.Services.AddHostedService<IngestionBackgroundService>();

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options => options.AddPolicy("web", policy =>
{
    if (allowedOrigins.Length > 0)
    {
        policy.WithOrigins(allowedOrigins).WithMethods("GET").AllowAnyHeader();
    }
}));

builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.Converters.Add(new DecimalStringJsonConverter()));

var app = builder.Build();

if (persistenceOptions.AutoMigrate)
{
    using var scope = app.Services.CreateScope();
    var initializer = scope.ServiceProvider.GetRequiredService<IDatabaseInitializer>();
    await initializer.MigrateAsync(CancellationToken.None);
}

app.UseMiddleware<ErrorHandlingMiddleware>();
app.UseCors("web");
app.MapMarketMindEndpoints();

app.Run();

public partial class Program;
