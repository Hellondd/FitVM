using Dapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Npgsql;

namespace FitVM.Pages;

public class CardsModel(NpgsqlDataSource db) : PageModel
{
    public IEnumerable<dynamic> Cards = [], Members = [];
    [BindProperty] public string? Id { get; set; }
    [BindProperty] public string Member { get; set; } = "";
    [BindProperty] public string Kind { get; set; } = "8 визитов";
    [BindProperty] public DateTime Starts { get; set; } = Club.Now.Date;
    [BindProperty] public DateTime Ends { get; set; } = Club.Now.Date.AddDays(29);
    [BindProperty] public int? Balance { get; set; } = 8;
    [BindProperty] public decimal Price { get; set; } = 2800;

    async Task Load(NpgsqlConnection c)
    {
        Members = await c.QueryAsync("SELECT id,name FROM members ORDER BY name");
        Cards = await c.QueryAsync("""
            SELECT a.*,m.name,a.starts::timestamp AS since,a.ends::timestamp AS until
            FROM cards a JOIN members m ON m.id=a.member ORDER BY m.name,a.ends DESC
            """);
    }

    public async Task<IActionResult> OnGet(string? edit, string? renew)
    {
        await using var c = await db.OpenConnectionAsync();
        await Load(c);
        if ((edit ?? renew) is not string key) return Page();
        var a = Cards.FirstOrDefault(x => x.id == key);
        if (a == null) return NotFound();
        Id = edit;
        Member = a.member;
        Kind = a.kind;
        Price = a.price;
        if (edit != null)
        {
            Starts = a.since;
            Ends = a.until;
            Balance = a.balance;
        }
        else
        {
            Starts = a.until >= Club.Now.Date ? a.until.AddDays(1) : Club.Now.Date;
            Ends = Starts.AddDays((a.until - a.since).Days);
            Balance = Kind switch { "Разовый" => 1, "8 визитов" => 8, _ => null };
        }
        return Page();
    }

    public async Task<IActionResult> OnPostSave()
    {
        await using var c = await db.OpenConnectionAsync();
        if (!Club.Kinds.Contains(Kind) || Ends < Starts || Price is <= 0 or >= 10000000000m ||
            decimal.Round(Price,2) != Price || Balance < 0 || (Balance == null && !Kind.StartsWith("Безлимит")))
            ModelState.AddModelError("", "Проверьте даты, стоимость и остаток. Пустой остаток допустим только для безлимита.");
        if (!ModelState.IsValid)
        {
            await Load(c);
            return Page();
        }

        // Продление создаёт новую продажу. У существующей карты нельзя сменить владельца.
        var key = Id ?? "А-" + Guid.NewGuid().ToString("N")[..10];
        var changed = await c.ExecuteAsync(Id == null ? """
            INSERT INTO cards SELECT @key,id,@Kind,@Starts,@Ends,@Balance,@Price FROM members WHERE id=@Member
            """ : """
            UPDATE cards SET kind=@Kind, starts=@Starts, ends=@Ends, balance=@Balance, price=@Price
            WHERE id=@key AND member=@Member
            """, new { key, Member, Kind, Starts, Ends, Balance, Price });
        if (changed == 0) return NotFound();
        HttpContext.Items["result"] = TempData["Notice"] = $"Сохранена карта {key}";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostDelete(string key)
    {
        await using var c = await db.OpenConnectionAsync();
        var count = await c.ExecuteAsync("""
            DELETE FROM cards WHERE id=@key AND NOT EXISTS (SELECT FROM visits WHERE card=@key)
            """, new { key });
        HttpContext.Items["result"] = TempData["Notice"] = count == 0 ?
            "Карта с посещениями защищена от удаления" : $"Удалена карта {key}";
        return RedirectToPage();
    }
}
