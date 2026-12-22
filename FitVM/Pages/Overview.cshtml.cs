using Dapper;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Npgsql;

namespace FitVM.Pages;

public class OverviewModel(NpgsqlDataSource db) : PageModel
{
    public record Point(string Metric, string Period, decimal Amount);
    public List<Point> Sales = [];
    public decimal[] Traffic = new decimal[7];
    public string[] Days = ["Пн","Вт","Ср","Чт","Пт","Сб","Вс"];
    public async Task OnGet()
    {
        await using var c = await db.OpenConnectionAsync();
        var rows = await c.QueryAsync<Point>(Club.Sql("summary"));
        foreach (var row in rows)
            if (row.Metric == "sales") Sales.Add(row);
            else Traffic[int.Parse(row.Period) - 1] = row.Amount;
    }
}
