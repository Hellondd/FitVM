using Dapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Npgsql;

namespace FitVM.Pages;

public class AccessModel(NpgsqlDataSource db) : PageModel
{
    public IEnumerable<dynamic> Devices = [], Members = [], Requests = [];
    public async Task OnGet()
    {
        await using var c = await db.OpenConnectionAsync();
        Devices = await c.QueryAsync("""
            SELECT d.*,m.name,expires AT TIME ZONE 'Europe/Moscow' AS deadline,
                   (a.ip IS NOT NULL AND NOT d.blocked AND expires > now()) AS active,
                   (SELECT max(at) AT TIME ZONE 'Europe/Moscow' FROM audit WHERE ip=d.ip) AS seen
            FROM devices d LEFT JOIN members m ON m.id=d.member
            LEFT JOIN phone_access a ON a.ip=d.ip ORDER BY active DESC,ip
            """);
        Requests = await c.QueryAsync("""
            SELECT ip,code FROM phone_requests WHERE valid_until>now()
            ORDER BY valid_until DESC LIMIT 10
            """);
        Members = await c.QueryAsync("SELECT id,name FROM members ORDER BY name");
    }

    public async Task<IActionResult> OnPostBind(string ip, string code, string member, int hours)
    {
        await using var c = await db.OpenConnectionAsync();
        if (!await Phone.Bind(c,ip,code,member,hours))
        {
            ModelState.AddModelError("", "Проверьте адрес и код с телефона, участника и срок от 1 до 720 часов. Заявка действует 10 минут.");
            await OnGet();
            return Page();
        }
        HttpContext.Items["result"] = TempData["Notice"] = $"Привязан {ip} → {member} на {hours} ч";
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
