using Npgsql;

namespace CourtHub.Api.Data;

public static class DbErrors
{
    public static bool IsUniqueViolation(this Exception exception, string constraintName) =>
        exception.Violates(PostgresErrorCodes.UniqueViolation, constraintName);

    public static bool IsForeignKeyViolation(this Exception exception, string constraintName) =>
        exception.Violates(PostgresErrorCodes.ForeignKeyViolation, constraintName);

    public static bool IsExclusionViolation(this Exception exception, string constraintName) =>
        exception.Violates(PostgresErrorCodes.ExclusionViolation, constraintName);

    /// <summary>Two serializable transactions, or a deadlock: PostgreSQL cancelled this one so the other could finish.</summary>
    public static bool IsSerializationConflict(this Exception exception) =>
        exception.FindPostgresError()?.SqlState
            is PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected;

    private static bool Violates(this Exception exception, string sqlState, string constraintName) =>
        exception.FindPostgresError() is { } error
        && error.SqlState == sqlState
        && error.ConstraintName == constraintName;

    // EF wraps the error differently for SaveChanges, bulk updates and transient failures.
    private static PostgresException? FindPostgresError(this Exception exception)
    {
        for (Exception? e = exception; e is not null; e = e.InnerException)
            if (e is PostgresException postgres) return postgres;
        return null;
    }
}
