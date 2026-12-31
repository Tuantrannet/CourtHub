using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CourtHub.Api.Data;

public static class DbErrors
{
    public static bool IsUniqueViolation(this DbUpdateException exception, string constraintName) =>
        exception.Violates(PostgresErrorCodes.UniqueViolation, constraintName);

    public static bool IsForeignKeyViolation(this DbUpdateException exception, string constraintName) =>
        exception.Violates(PostgresErrorCodes.ForeignKeyViolation, constraintName);

    private static bool Violates(this DbUpdateException exception, string sqlState, string constraintName) =>
        exception.InnerException is PostgresException postgres
        && postgres.SqlState == sqlState
        && postgres.ConstraintName == constraintName;
}
