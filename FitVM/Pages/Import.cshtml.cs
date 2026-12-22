using Dapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Npgsql;
using System.Text.Json;

namespace FitVM.Pages;

[RequestSizeLimit(5_000_000)]
public class ImportModel(NpgsqlDataSource db, ILogger<ImportModel> log) : PageModel
{
    public IEnumerable<dynamic> History = [];
    public Report Report = new();
    public long Selected;

    public async Task OnGet(long? id)
    {
        await using var c = await db.OpenConnectionAsync();
        History = await c.QueryAsync("SELECT id,filename,created AT TIME ZONE 'Europe/Moscow' AS created FROM imports ORDER BY id DESC LIMIT 20");
        Selected = id ?? History.First().id;
        string? json = await c.QuerySingleOrDefaultAsync<string>("SELECT report::text FROM imports WHERE id=@Selected", new { Selected });
        if (json != null) Report = JsonSerializer.Deserialize<Report>(json)!;
    }

    public async Task<IActionResult> OnPost(IFormFile? book)
    {
        if (book == null || book.Length > 4 * 1024 * 1024 || !book.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
            ModelState.AddModelError("", "Выберите книгу .xlsx размером до 4 МБ");
        else
        {
            try
            {
                using var stream = book.OpenReadStream();
                var batch = ExcelReader.Read(stream, Club.Now.Date);
                var id = await Importer.Save(db, batch, Path.GetFileName(book.FileName));
                return RedirectToPage(new { id });
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Ошибка импорта");
                ModelState.AddModelError("", ex is InvalidDataException ? ex.Message : "Импорт не выполнен. Проверьте формат книги и подключение к базе.");
            }
        }
        await OnGet(null);
        return Page();
    }
}

