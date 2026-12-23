using Anichron.Infrastructure.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using System.Data.Common;

namespace Anichron.Infrastructure.Data;

/// <summary>
/// Makes the role the API and Worker connect as: no attribute but <c>LOGIN</c>, DML on every table in <c>public</c> but
/// the migration history, and usage of its sequences. Every run resets the attributes and the password and grants again.
/// </summary>
public static class RuntimeRole
{
    private const string existingRoleSql = """
        SELECT rolsuper, EXISTS (
            SELECT FROM pg_shdepend
            WHERE refclassid = 'pg_authid'::regclass AND refobjid = pg_roles.oid AND deptype = 'o')
        FROM pg_roles
        WHERE rolname = @name
        """;

    private const string statementsSql = $"""
        SELECT statement FROM (VALUES
            (1, CASE WHEN NOT EXISTS (SELECT FROM pg_roles WHERE rolname = @name) THEN format('CREATE ROLE %I', @name) END),
            (2, format('ALTER ROLE %I WITH LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD %L',
                @name, @verifier)),
            (3, format('GRANT CONNECT ON DATABASE %I TO %I', current_database(), @name)),
            (4, format('GRANT USAGE ON SCHEMA public TO %I', @name)),
            (5, format('GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO %I', @name)),
            (6, format('REVOKE ALL ON TABLE public.%I FROM %I', '{HistoryRepository.DefaultTableName}', @name)),
            (7, format('GRANT USAGE ON ALL SEQUENCES IN SCHEMA public TO %I', @name)),
            (8, 'REVOKE CREATE ON SCHEMA public FROM PUBLIC')
        ) AS steps (step, statement)
        WHERE statement IS NOT NULL
        ORDER BY step
        """;

    /// <summary>Refuses, before anything is migrated, a name that is already a superuser's or an owner's.</summary>
    /// <param name="database">A database connected as its owner.</param>
    /// <param name="role">The role's settings.</param>
    /// <param name="ct">Cancels the check.</param>
    /// <exception cref="RuntimeRoleSettingsException">The name is a superuser's or an owner's.</exception>
    // Stryker disable all
    public static async Task ThrowIfPrivilegedAsync(DatabaseFacade database, RuntimeRoleSettings role, CancellationToken ct)
    {
        await database.OpenConnectionAsync(ct);
        try
        {
            await using var existing = Command(database.GetDbConnection(), transaction: null, existingRoleSql);
            Parameter(existing, "name", role.Username!);
            await using var reader = await existing.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
                role.ThrowIfPrivileged(reader.GetBoolean(0), reader.GetBoolean(1));
        }
        finally
        {
            await database.CloseConnectionAsync();
        }
    }

    /// <summary>Makes or repairs the role, in one transaction. Runs as the migration's last step, under its advisory lock.</summary>
    /// <param name="database">A database connected as its owner.</param>
    /// <param name="role">The role's name and password, already checked by <see cref="RuntimeRoleSettings.ThrowIfUnusable"/>
    /// and <see cref="ThrowIfPrivilegedAsync"/>.</param>
    /// <param name="ct">Cancels the step.</param>
    // Stryker disable all
    public static async Task EnsureAsync(DatabaseFacade database, RuntimeRoleSettings role, CancellationToken ct)
    {
        await database.OpenConnectionAsync(ct);
        try
        {
            var connection = database.GetDbConnection();
            await using var transaction = await connection.BeginTransactionAsync(ct);

            List<string> statements = [];
            await using (var build = Command(connection, transaction, statementsSql))
            {
                Parameter(build, "name", role.Username!);
                Parameter(build, "verifier", ScramVerifier.Of(role.Password!));
                await using var reader = await build.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                    statements.Add(reader.GetString(0));
            }

            foreach (var statement in statements)
            {
                await using var command = Command(connection, transaction, statement);
                await command.ExecuteNonQueryAsync(ct);
            }

            await transaction.CommitAsync(ct);
        }
        finally
        {
            await database.CloseConnectionAsync();
        }
    }

    // Stryker disable all
    private static DbCommand Command(DbConnection connection, DbTransaction? transaction, string sql)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        return command;
    }

    // Stryker disable all
    private static void Parameter(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
