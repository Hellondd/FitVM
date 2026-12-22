using Npgsql;
using Dapper;

namespace FitVM;

public static class Club
{
    static readonly TimeZoneInfo Moscow = TimeZoneInfo.FindSystemTimeZoneById("Europe/Moscow");
    public static DateTime Now => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Moscow);
    public static readonly string[] Zones = ["Тренажёрный зал", "Бассейн", "Групповые", "Йога"];
    public static readonly string[] Kinds = ["Разовый", "8 визитов", "Безлимит утро", "Безлимит полный"];

    public static string Sql(string name)
    {
        using var reader = new StreamReader(typeof(Club).Assembly.GetManifestResourceStream($"FitVM.Sql.{name}.sql")!);
        return reader.ReadToEnd();
    }

    public static async Task Initialize(NpgsqlDataSource db, string root)
    {
        await using var connection = await db.OpenConnectionAsync();
        await connection.ExecuteAsync(Sql("schema") + Sql("audit"));
        if (!await connection.ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT FROM imports)"))
        {
            using var file = File.OpenRead(Path.Combine(root, "Data", "fitness.xlsx"));
            await Importer.Save(db, ExcelReader.Read(file, Now.Date), "fitness.xlsx");
        }
    }
}

