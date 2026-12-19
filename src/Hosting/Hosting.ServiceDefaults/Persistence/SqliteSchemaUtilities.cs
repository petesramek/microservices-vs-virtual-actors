namespace Hosting.ServiceDefaults.Persistence;

using System.Data.Common;

/// <summary>
/// Provides small SQLite schema-inspection and command helpers for startup
/// schema upgrades.
/// </summary>
public static class SqliteSchemaUtilities
{
    /// <summary>
    /// Determines whether a SQLite table contains a named column.
    /// </summary>
    /// <param name="connection">The open SQLite connection.</param>
    /// <param name="tableName">The table to inspect.</param>
    /// <param name="columnName">The column to find.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns><see langword="true"/> when the column exists.</returns>
    public static async Task<bool> HasColumnAsync(
        DbConnection connection,
        string tableName,
        string columnName,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);
        ArgumentException.ThrowIfNullOrWhiteSpace(columnName);

        string escapedTableName = tableName.Replace("\"", "\"\"", StringComparison.Ordinal);
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = $"PRAGMA table_info(\"{escapedTableName}\")";

        await using DbDataReader reader = await command
            .ExecuteReaderAsync(cancellationToken)
            .ConfigureAwait(false);

        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            if (string.Equals(
                reader.GetString(1),
                columnName,
                StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Executes one SQLite schema statement on an open connection.
    /// </summary>
    /// <param name="connection">The open SQLite connection.</param>
    /// <param name="sql">The schema statement.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task representing the command execution.</returns>
    public static async Task ExecuteAsync(
        DbConnection connection,
        string sql,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);

        await using DbCommand command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}
