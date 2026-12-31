using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CourtHub.Api.Data;

public static class DbErrors
{
    public static bool IsUniqueViolation(this DbUpdateException exception, string constraintName) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } postgres
        && postgres.ConstraintName == constraintName;
}
