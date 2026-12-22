using Dapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Npgsql;

namespace FitVM.Pages;

public class AccessModel(NpgsqlDataSource db) : PageModel
{
    public IEnumerable<dynamic> Devices = [], Members = [];
    public async Task OnGet()
    {
        await using var c = await db.OpenConnectionAsync();
        Devices = await c.QueryAsync("""
            SELECT d.*,m.name,expires AT TIME ZONE 'Europe/Moscow' AS deadline,
                   expires > now() AS active,
                   (SELECT max(at) AT TIME ZONE 'Europe/Moscow' FROM audit WHERE ip=d.ip) AS seen
            FROM devices d LEFT JOIN members m ON m.id=d.member ORDER BY ip
            """);
        Members = await c.QueryAsync("SELECT id,name FROM members ORDER BY name");
    }

    public async Task<IActionResult> OnPostBind(string ip, string member, int hours)
    {
        await using var c = await db.OpenConnectionAsync();
        if (!ExcelReader.IPv4(ip) || ip.StartsWith("127.") || ip == "172.29.73.1" || hours is < 1 or > 720 ||
            !await c.ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT FROM members WHERE id=@member)", new { member }))
        {
            ModelState.AddModelError("", "Проверьте IPv4 телефона, клиента и срок от 1 до 720 часов. Адрес шлюза Docker недоступен.");
            await OnGet();
            return Page();
        }
        await c.ExecuteAsync("""
            INSERT INTO devices VALUES (@ip,@member,'Телефон',now()+make_interval(hours => @hours),false)
            ON CONFLICT(ip) DO UPDATE SET member=excluded.member, label=excluded.label,
                expires=excluded.expires, blocked=false
            """, new { ip, member, hours });
        HttpContext.Items["result"] = $"Привязан {ip} → {member} на {hours} ч";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostRevoke(string ip)
    {
        await using var c = await db.OpenConnectionAsync();
        await c.ExecuteAsync("DELETE FROM devices WHERE ip=@ip", new { ip });
        HttpContext.Items["result"] = $"Отозван {ip}";
        return RedirectToPage();
    }
}

