using Dapper;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Npgsql;

namespace FitVM.Pages;

public class AuditModel(NpgsqlDataSource db) : PageModel
{
    public IEnumerable<dynamic> Rows = [];
    public async Task OnGet(string? ip, int? status, string? action)
    {
        await using var c = await db.OpenConnectionAsync();
        Rows = await c.QueryAsync("""
            SELECT at AT TIME ZONE 'Europe/Moscow' AS localtime,* FROM audit
            WHERE (@ip::text IS NULL OR ip=@ip) AND (@status::int IS NULL OR status=@status)
              AND (@action::text IS NULL OR action ILIKE '%' || @action || '%')
            ORDER BY id DESC LIMIT 200
            """, new { ip, status, action });
    }
}
