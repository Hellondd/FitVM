using Dapper;
using Npgsql;

namespace FitVM;

public static class CheckIn
{
    public const string Success = "Вход отмечен";
    public static string? Refusal(DateTime today, DateTime start, DateTime end, int? balance)
    {
        if (today.Date < start.Date) return "Срок ещё не начался";
        if (today.Date > end.Date) return "Абонемент истёк";
        if (balance is <= 0) return "Визиты закончились";
        return null;
    }

    public static async Task<string> Record(NpgsqlDataSource db, string member, string card, string zone, DateTime now)
    {
        if (!Club.Zones.Contains(zone)) return "Неизвестная зона";
        await using var c = await db.OpenConnectionAsync();
        await using var tx = await c.BeginTransactionAsync();
        // Вторая попытка ждёт фиксации первой, а затем видит новый остаток.
        var pass = await c.QuerySingleOrDefaultAsync<(DateTime Start, DateTime End, int? Balance)?>("""
            SELECT starts::timestamp, ends::timestamp, balance FROM cards
            WHERE id=@card AND member=@member FOR UPDATE
            """, new { card, member }, tx);
        if (pass == null) return "Карта недоступна";
        var reason = Refusal(now, pass.Value.Start, pass.Value.End, pass.Value.Balance);
        if (reason != null) return reason;
        // NULL означает безлимит, в PostgreSQL NULL - 1 остаётся NULL.
        await c.ExecuteAsync("""
            UPDATE cards SET balance=balance-1 WHERE id=@card;
            INSERT INTO visits VALUES (@id,@card,@now,@zone,true);
            """, new { id = Guid.NewGuid().ToString(), card, zone, now }, tx);
        await tx.CommitAsync();
        return Success;
    }
}
