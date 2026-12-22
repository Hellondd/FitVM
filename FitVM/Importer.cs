using System.Text.Json;
using Dapper;
using Npgsql;

namespace FitVM;

public static class Importer
{
    public static async Task<long> Save(NpgsqlDataSource db, Batch batch, string filename)
    {
        await using var connection = await db.OpenConnectionAsync();
        await using var tx = await connection.BeginTransactionAsync();
        var initialized = await connection.ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT FROM imports)", transaction: tx);
        foreach (var entry in batch.Entries)
        {
            // Отозванная привязка не должна ожить при повторной загрузке книги.
            if (entry.Sheet == "IP-доступ" && (entry.Key == "127.0.0.1" || initialized))
            {
                batch.Report.Skipped.Add(new(entry.Sheet, entry.Row, entry.Key,
                    entry.Key == "127.0.0.1" ? "Встроенный доступ ВМ" : "После запуска адресами управляет администратор"));
                continue;
            }
            var count = await connection.ExecuteAsync(entry.Sql + " ON CONFLICT DO NOTHING", entry.Values, tx);
            if (count == 0)
                batch.Report.Skipped.Add(new(entry.Sheet, entry.Row, entry.Key, "Уже есть в базе"));
            else batch.Report.Added[entry.Sheet]++;
        }

        var id = await connection.ExecuteScalarAsync<long>(
            "INSERT INTO imports(filename,report) VALUES (@filename,CAST(@report AS jsonb)) RETURNING id",
            new { filename, report = JsonSerializer.Serialize(batch.Report) }, tx);
        await tx.CommitAsync();
        return id;
    }
}

