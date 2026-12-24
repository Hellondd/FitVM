using System.Security.Cryptography;
using Dapper;
using Npgsql;

namespace FitVM;

public static class Phone
{
    const string Cookie = "FitVM.Phone";

    // User-Agent помогает не выдать код обычному ПК, но не удостоверяет устройство.
    public static bool Mobile(string agent) =>
        agent.Contains("iPhone", StringComparison.OrdinalIgnoreCase) ||
        (agent.Contains("Android", StringComparison.OrdinalIgnoreCase) &&
         agent.Contains("Mobile", StringComparison.OrdinalIgnoreCase));

    public static string? Fingerprint(HttpContext ctx, bool issue)
    {
        var key = ctx.Request.Cookies[Cookie];
        if (key is not { Length: 64 } || !key.All(Uri.IsHexDigit))
        {
            if (!issue) return null;
            key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            ctx.Response.Cookies.Append(Cookie, key, new CookieOptions {
                HttpOnly = true, IsEssential = true, SameSite = SameSiteMode.Lax,
                Path = "/", Secure = ctx.Request.IsHttps, MaxAge = TimeSpan.FromDays(30)
            });
        }
        return Convert.ToHexString(SHA256.HashData(Convert.FromHexString(key)));
    }

    public static async Task<string> Request(NpgsqlConnection c, string ip, string digest)
    {
        // Короткий номер нужен только для сверки на локальной панели.
        var code = digest[..8];
        await c.ExecuteAsync("""
            INSERT INTO phone_requests(ip, digest, code, valid_until)
            VALUES (@ip, @digest, @code, now() + interval '10 minutes')
            ON CONFLICT (ip, digest) DO UPDATE SET valid_until=excluded.valid_until
            """, new {ip,digest,code});
        return code;
    }

    public static async Task<bool> Bind(NpgsqlConnection c, string ip, string code, string member, int hours)
    {
        if (!ExcelReader.IPv4(ip) || ip.StartsWith("127.") || ip=="172.29.73.1" ||
            hours is < 1 or > 720 || string.IsNullOrWhiteSpace(code)) return false;
        await using var tx = await c.BeginTransactionAsync();
        await c.ExecuteAsync("LOCK TABLE phone_access IN EXCLUSIVE MODE", transaction: tx);
        var matches = (await c.QueryAsync<string>("""
            SELECT digest FROM phone_requests
            WHERE ip=@ip AND code=@code AND valid_until > clock_timestamp()
            AND EXISTS(SELECT FROM members WHERE id=@member) FOR UPDATE
            """, new {ip,code=code.Trim().ToUpperInvariant(),member},tx)).ToList();
        if (matches.Count != 1) return false;
        await c.ExecuteAsync("""
            INSERT INTO devices VALUES (@ip,@member,'Телефон',now()+make_interval(hours => @hours),false)
            ON CONFLICT(ip) DO UPDATE SET member=excluded.member, label=excluded.label,
                expires=excluded.expires, blocked=false;
            INSERT INTO phone_access(singleton,ip,digest) VALUES(true,@ip,@digest)
            ON CONFLICT(singleton) DO UPDATE SET ip=excluded.ip,digest=excluded.digest;
            DELETE FROM phone_requests WHERE digest=@digest OR valid_until<=now();
            """, new {ip,member,hours,digest=matches[0]},tx);
        await tx.CommitAsync();
        return true;
    }
}
