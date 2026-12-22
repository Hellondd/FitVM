using Dapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Npgsql;

namespace FitVM.Pages;

public class MemberModel(NpgsqlDataSource db) : PageModel
{
    public string Name = "";
    public IEnumerable<dynamic> Cards = [], Visits = [];
    public async Task<IActionResult> OnGet()
    {
        var member = Visitor.Current(HttpContext).Member;
        if (member == null) return RedirectToPage("/Overview");
        await using var c = await db.OpenConnectionAsync();
        Name = await c.QuerySingleAsync<string>("SELECT name FROM members WHERE id=@member", new { member });
        Cards = await c.QueryAsync("""
            SELECT *,starts::timestamp AS since,ends::timestamp AS until FROM cards
            WHERE member=@member ORDER BY ends DESC
            """, new { member });
        Visits = await c.QueryAsync("""
            SELECT v.* FROM visits v JOIN cards a ON a.id=v.card
            WHERE a.member=@member ORDER BY entered DESC
            """, new { member });
        return Page();
    }

    public async Task<IActionResult> OnPostCheckIn(string card, string zone)
    {
        var member = Visitor.Current(HttpContext).Member;
        if (member == null) return StatusCode(403);
        var result = await CheckIn.Record(db, member, card, zone, Club.Now);
        HttpContext.Items["result"] = TempData["Notice"] = result;
        return RedirectToPage();
    }
}
