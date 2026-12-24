using Dapper;
using FitVM;
using Npgsql;
using Xunit;

public class PostgresRulesTests
{
    static readonly DateTime Now = new(2026, 12, 22, 10, 0, 0);

    // Тот же запрос, что в Gate.cs: привязка действует, пока не отозвана, не заблокирована и не истекла.
    const string MemberByIp = "SELECT member FROM devices WHERE ip=@ip AND NOT blocked AND expires > now()";

    // Каждый тест работает в своей схеме со случайным именем и убирает только её.
    static async Task WithDb(Func<NpgsqlDataSource, NpgsqlConnection, Task> body)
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
            await Importer.Save(db, ExcelTests.Read(), "book.xlsx");
            await body(db, c);
        }
        finally
        {
            await c.ExecuteAsync($"DROP SCHEMA {schema} CASCADE");
        }
    }

    [Fact, Trait("Category", "Integration")]
    public Task UnlimitedCardNeverSpendsBalance() => WithDb(async (db, c) =>
    {
        Assert.Equal(CheckIn.Success, await CheckIn.Record(db, "У-102", "А-102", "Бассейн", Now));
        Assert.Equal(CheckIn.Success, await CheckIn.Record(db, "У-102", "А-102", "Йога", Now.AddHours(1)));
        Assert.Null(await c.ExecuteScalarAsync<int?>("SELECT balance FROM cards WHERE id='А-102'"));
        Assert.Equal(2, await c.ExecuteScalarAsync<int>(
            "SELECT count(*) FROM visits WHERE card='А-102' AND entered >= '2026-12-22'"));
    });

    [Fact, Trait("Category", "Integration")]
    public Task RefusedCheckInChangesNothing() => WithDb(async (db, c) =>
    {
        var visits = await c.ExecuteScalarAsync<int>("SELECT count(*) FROM visits");
        var balance = await c.ExecuteScalarAsync<int>("SELECT balance FROM cards WHERE id='А-101'");

        Assert.Equal("Неизвестная зона", await CheckIn.Record(db, "У-101", "А-101", "Склад", Now));
        Assert.Equal("Абонемент истёк", await CheckIn.Record(db, "У-106", "А-106", "Йога", Now));
        Assert.Equal("Карта недоступна", await CheckIn.Record(db, "У-101", "А-104", "Йога", Now));
        Assert.Equal("Срок ещё не начался",
            await CheckIn.Record(db, "У-101", "А-101", "Йога", new DateTime(2026, 10, 31, 12, 0, 0)));

        Assert.Equal(visits, await c.ExecuteScalarAsync<int>("SELECT count(*) FROM visits"));
        Assert.Equal(balance, await c.ExecuteScalarAsync<int>("SELECT balance FROM cards WHERE id='А-101'"));
    });

    [Fact, Trait("Category", "Integration")]
    public Task DatabaseRejectsBrokenRows() => WithDb(async (db, c) =>
    {
        var statements = new[]
        {
            "INSERT INTO cards VALUES ('Т1','У-101','8 визитов','2026-12-05','2026-12-01',5,100)",
            "INSERT INTO cards VALUES ('Т2','У-101','8 визитов','2026-12-01','2026-12-31',-1,100)",
            "INSERT INTO cards VALUES ('Т3','У-101','8 визитов','2026-12-01','2026-12-31',5,0)",
            "INSERT INTO cards VALUES ('Т4','У-101','8 визитов','2026-12-01','2026-12-31',NULL,100)",
            "INSERT INTO cards VALUES ('Т5','У-101','Золото','2026-12-01','2026-12-31',5,100)",
            "INSERT INTO visits VALUES ('1001','А-101','2026-12-01 10:00','Йога',true)",
            "INSERT INTO visits VALUES ('Т6','НЕТ','2026-12-01 10:00','Йога',true)"
        };
        foreach (var sql in statements)
            await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync(sql));
        Assert.Equal(18, await c.ExecuteScalarAsync<int>("SELECT count(*) FROM cards"));
        Assert.Equal(30, await c.ExecuteScalarAsync<int>("SELECT count(*) FROM visits"));
    });

    [Fact, Trait("Category", "Integration")]
    public Task DeviceBindingExpiresAndBlocks() => WithDb(async (db, c) =>
    {
        Task<string?> Lookup(string ip) => c.QuerySingleOrDefaultAsync<string>(MemberByIp, new { ip });

        Assert.Equal("У-101", await Lookup("192.168.4.25"));
        Assert.Equal("У-106", await Lookup("192.168.4.31"));
        Assert.Null(await Lookup("192.168.4.47"));
        Assert.Null(await Lookup("10.1.1.1"));

        await c.ExecuteAsync("UPDATE devices SET expires = now() - interval '1 minute' WHERE ip='192.168.4.25'");
        Assert.Null(await Lookup("192.168.4.25"));
    });

    [Fact, Trait("Category", "Integration")]
    public Task ReimportAddsNothingNew() => WithDb(async (db, c) =>
    {
        var again = ExcelTests.Read();
        await Importer.Save(db, again, "again.xlsx");
        Assert.All(again.Report.Added.Values, n => Assert.Equal(0, n));
        Assert.Equal(15, await c.ExecuteScalarAsync<int>("SELECT count(*) FROM members"));
        Assert.Equal(18, await c.ExecuteScalarAsync<int>("SELECT count(*) FROM cards"));
        Assert.Equal(30, await c.ExecuteScalarAsync<int>("SELECT count(*) FROM visits"));
        Assert.Equal(2, await c.ExecuteScalarAsync<int>("SELECT count(*) FROM imports"));
    });

    [Fact, Trait("Category", "Integration")]
    public Task SummaryMatchesIndependentTotals() => WithDb(async (db, c) =>
    {
        async Task<List<FitVM.Pages.OverviewModel.Point>> Summary() =>
            (await c.QueryAsync<FitVM.Pages.OverviewModel.Point>(Club.Sql("summary"))).ToList();

        var points = await Summary();
        Assert.Equal(await c.ExecuteScalarAsync<decimal>("SELECT sum(price) FROM cards"),
            points.Where(p => p.Metric == "sales").Sum(p => p.Amount));
        Assert.Equal(await c.ExecuteScalarAsync<decimal>("SELECT count(*) FROM visits WHERE attended"),
            points.Where(p => p.Metric == "traffic").Sum(p => p.Amount));
        Assert.Equal(await c.ExecuteScalarAsync<decimal>(
                "SELECT sum(price) FROM cards WHERE starts >= '2026-11-01' AND starts < '2026-12-01'"),
            points.Single(p => p.Metric == "sales" && p.Period == "2026-11").Amount);

        await c.ExecuteAsync("INSERT INTO cards VALUES ('А-тест','У-103','8 визитов','2027-03-05','2027-05-05',8,1000)");
        Assert.Equal(1000m, (await Summary()).Single(p => p.Metric == "sales" && p.Period == "2027-03").Amount);
    });
}
