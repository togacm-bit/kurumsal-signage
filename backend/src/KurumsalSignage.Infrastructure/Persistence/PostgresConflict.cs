using Npgsql;

namespace KurumsalSignage.Infrastructure.Persistence;

/// <summary>
/// PostgreSQL eşzamanlı yazma çakışmalarının (benzersiz/PK ihlali, serialization failure,
/// deadlock) istisna zincirinden tanınması (spec 0008).
/// </summary>
internal static class PostgresConflict
{
    private const string UniqueViolation = "23505";
    private const string SerializationFailure = "40001";
    private const string DeadlockDetected = "40P01";

    public static bool IsConflict(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException postgres
                && postgres.SqlState is UniqueViolation or SerializationFailure or DeadlockDetected)
            {
                return true;
            }
        }

        return false;
    }
}
