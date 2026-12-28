using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Anichron.Core.Data;

public static class UniqueViolations
{
    public static bool IsUniqueViolation(this DbUpdateException ex)
        => ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    public static bool IsUniqueViolation(this DbUpdateException ex, string indexName)
        => ex.IsUniqueViolation() && ((PostgresException)ex.InnerException!).ConstraintName == indexName;
}
