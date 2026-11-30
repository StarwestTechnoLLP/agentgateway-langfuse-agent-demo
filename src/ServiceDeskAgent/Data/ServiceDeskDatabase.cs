using System.Reflection;
using Microsoft.Data.Sqlite;

namespace ServiceDeskAgent.Data;

/// <summary>
/// The service desk's SQLite database: employees, devices, services, incidents, a full-text
/// knowledge base (FTS5) and tickets. On first use the file is created from the embedded
/// <c>schema.sql</c> and <c>seed.sql</c>. Tickets persist across runs; <c>make db-reset</c> deletes
/// the file so the next run starts from the seed again.
/// </summary>
public static class ServiceDeskDatabase
{
    private static string _connectionString = "";

    public static void Initialize(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            DefaultTimeout = 10,
        }.ToString();

        using var connection = Open();
        if (!TableExists(connection, "employees"))
        {
            using var transaction = connection.BeginTransaction();
            Execute(connection, transaction, ReadScript("schema.sql"));
            Execute(connection, transaction, ReadScript("seed.sql"));
            transaction.Commit();
        }
    }

    /// <summary>
    /// Runs a query on the thread pool and maps each row. Microsoft.Data.Sqlite does blocking I/O
    /// even in its async methods, so this is what lets concurrent tool calls query in parallel.
    /// </summary>
    public static Task<List<T>> QueryAsync<T>(string sql, Func<SqliteDataReader, T> map, params (string Name, object? Value)[] parameters) =>
        Task.Run(() =>
        {
            using var connection = Open();
            using var command = CreateCommand(connection, sql, parameters);
            using var reader = command.ExecuteReader();

            var rows = new List<T>();
            while (reader.Read())
            {
                rows.Add(map(reader));
            }

            return rows;
        });

    /// <summary>Runs a statement on the thread pool and returns the first column of the first row.</summary>
    public static Task<object?> ScalarAsync(string sql, params (string Name, object? Value)[] parameters) =>
        Task.Run(() =>
        {
            using var connection = Open();
            using var command = CreateCommand(connection, sql, parameters);
            return command.ExecuteScalar();
        });

    private static SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }

    private static SqliteCommand CreateCommand(SqliteConnection connection, string sql, (string Name, object? Value)[] parameters)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        return command;
    }

    private static bool TableExists(SqliteConnection connection, string table)
    {
        using var command = CreateCommand(connection, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $name", [("$name", table)]);
        return Convert.ToInt64(command.ExecuteScalar()) > 0;
    }

    private static void Execute(SqliteConnection connection, SqliteTransaction transaction, string sql)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static string ReadScript(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Embedded SQL script '{name}' not found.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
