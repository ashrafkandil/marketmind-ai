# Build context: repository root (docker build -f src/api/Dockerfile .)
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build

WORKDIR /src
COPY src/api/ ./src/api/
RUN dotnet publish src/api/MarketMind.Api/MarketMind.Api.csproj -c Release -o /out /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime

WORKDIR /app

ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    MARKETMIND_WORKSPACE_ROOT=/app

COPY --from=build /out ./
COPY samples/synthetic-wti-daily.csv samples/synthetic-wti-daily.csv
COPY samples/synthetic-wti-metadata.json samples/synthetic-wti-metadata.json

RUN mkdir -p /app/data/raw-snapshots && chown -R "$APP_UID:$APP_UID" /app
USER $APP_UID

EXPOSE 8080

ENTRYPOINT ["dotnet", "MarketMind.Api.dll"]
