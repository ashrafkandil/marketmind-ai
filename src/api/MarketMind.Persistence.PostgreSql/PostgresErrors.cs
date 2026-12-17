using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MarketMind.Persistence.PostgreSql;

internal static class PostgresErrors
{
    public static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: "23505" };
}
