using Dapper;
using FitVM;
using Npgsql;
using Xunit;

public class PostgresTests
{
    [Fact, Trait("Category","Integration")]
    public async Task ImportSummaryAndCompetingCheckIns()
    {
        var settings = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("TEST_DB")
            ?? throw new InvalidOperationException("Укажите TEST_DB для интеграционного теста (см. README)."));
        var schema = "test_" + Guid.NewGuid().ToString("N");
        settings.SearchPath = schema;
        await using var db = NpgsqlDataSource.Create(settings.ToString());
        await using var c = await db.OpenConnectionAsync();
        await c.ExecuteAsync($"CREATE SCHEMA {schema}");
        try
        {
            await c.ExecuteAsync(Club.Sql("schema") + Club.Sql("audit"));
            await Importer.Save(db, ExcelTests.Read(), "first.xlsx");
            await Importer.Save(db, ExcelTests.Read(), "again.xlsx");
            Assert.Equal(15, await c.ExecuteScalarAsync<int>("SELECT count(*) FROM members"));
            Assert.Equal(18, await c.ExecuteScalarAsync<int>("SELECT count(*) FROM cards"));
            Assert.Equal(30, await c.ExecuteScalarAsync<int>("SELECT count(*) FROM visits"));
            var points = (await c.QueryAsync<FitVM.Pages.OverviewModel.Point>(Club.Sql("summary"))).ToList();
            Assert.Equal(53200, points.Where(p=>p.Metric=="sales").Sum(p=>p.Amount));
            Assert.Equal(23, points.Where(p=>p.Metric=="traffic").Sum(p=>p.Amount));

            var now = new DateTime(2026,12,22,10,0,0);
            Task<string> Enter(string member, string card) => CheckIn.Record(db, member, card, "Йога", now);
            Assert.Equal("Карта недоступна", await Enter("У-101","А-108"));
            Assert.Equal("Абонемент истёк", await Enter("У-114","А-114"));
            Assert.Equal(CheckIn.Success, await Enter("У-102","А-102"));
            var results = await Task.WhenAll(Enter("У-108","А-108"), Enter("У-108","А-108"));
            Assert.Single(results, s => s == CheckIn.Success);
            Assert.Single(results, s => s == "Визиты закончились");
            Assert.Equal(32, await c.ExecuteScalarAsync<int>("SELECT count(*) FROM visits"));
            Assert.Equal(0, await c.ExecuteScalarAsync<int>("SELECT balance FROM cards WHERE id='А-108'"));

            var broken = new Batch();
            broken.Report.Added["test"] = 0;
            broken.Entries.Add(new("test", 1, "x", "INSERT INTO members SELECT 'x',name,phone,born,registered FROM members LIMIT 1", new {}));
            broken.Entries.Add(new("test", 2, "y", "INSERT INTO missing_table VALUES(1)", new {}));
            await Assert.ThrowsAsync<PostgresException>(() => Importer.Save(db, broken, "rollback.xlsx"));
            Assert.Equal(15, await c.ExecuteScalarAsync<int>("SELECT count(*) FROM members"));
        }
        finally
        {
            await c.ExecuteAsync($"DROP SCHEMA {schema} CASCADE");
        }
    }
}
