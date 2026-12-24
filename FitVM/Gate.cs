using System.Net;
using Dapper;
using Npgsql;

namespace FitVM;

public record Visitor(string Ip, bool Admin, string? Member)
{
    public static Visitor Current(HttpContext context) => (Visitor)context.Items[typeof(Visitor)]!;
}

public class Gate(RequestDelegate next, IConfiguration config)
{
    // Привязка действует, пока не отозвана, не заблокирована и не истёк срок.
    public const string MemberByIp = """
        SELECT d.member FROM devices d JOIN phone_access a ON a.ip=d.ip
        WHERE d.ip=@ip AND a.digest=@digest AND NOT d.blocked AND d.expires>now()
        """;

    public static (string Ip, bool Admin, bool Allowed) Source(IPAddress? remote, string? proxy,
        string forwarded, string channel)
    {
        if (remote?.IsIPv4MappedToIPv6 == true) remote = remote.MapToIPv4();
        var peer = remote?.ToString() ?? "unknown";
        if (string.IsNullOrEmpty(proxy))
            return (peer, remote != null && IPAddress.IsLoopback(remote), remote != null);

        if (peer != proxy || !ExcelReader.IPv4(forwarded))
            return (peer, false, false);

        // Только nginx на отдельном порту, опубликованном на loopback хоста.
        return (forwarded, channel == "local", channel is "local" or "phone");
    }

    public static bool CanEnter(bool admin, string? member, PathString path) =>
        admin || member != null && (path == "/" || path == "/Club" || path == "/site.css");

    public async Task InvokeAsync(HttpContext ctx, NpgsqlDataSource db)
    {
        var req = ctx.Request;
        var (ip, admin, allowed) = Source(ctx.Connection.RemoteIpAddress, config["TrustedProxy"],
            req.Headers["X-Forwarded-For"].ToString(), req.Headers["X-FitVM-Channel"].ToString());
        // Для прямой проверки по Wi-Fi допускаем к регистрации только заданный IP.
        // В Compose nginx сохраняет независимый сетевой фильтр.
        var onlyIp = config["AllowedPhoneIp"];
        if (!admin && onlyIp != null && ip != onlyIp) allowed = false;
        string? member = null;
        var mobile = Phone.Mobile(req.Headers.UserAgent.ToString());
        var client = admin ? "Локально" : mobile ? "Мобильный" : "Другой";
        string? pairing = null;
        if (allowed && !admin && mobile)
        {
            var issue = HttpMethods.IsGet(req.Method) && (req.Path == "/" || req.Path == "/Club");
            var digest = Phone.Fingerprint(ctx,issue);
            if (digest != null)
            {
                await using var c = await db.OpenConnectionAsync();
                member = await c.QuerySingleOrDefaultAsync<string>(MemberByIp, new { ip, digest });
                if (issue && member == null)
                    pairing = await Phone.Request(c,ip,digest);
            }
        }

        ctx.Items[typeof(Visitor)] = new Visitor(ip, admin, member);
        ctx.Response.Headers.CacheControl = "no-store";
        int status = 500;
        try
        {
            if (allowed && CanEnter(admin, member, req.Path)) await next(ctx);
            else
            {
                ctx.Response.StatusCode = 403;
                ctx.Response.ContentType = "text/plain; charset=utf-8";
                var reason = !allowed ? "сетевой фильтр" : !mobile ? "не телефон" :
                    member == null ? "нет привязки" : "нет прав";
                ctx.Items["result"] = "Отказ в доступе, " + reason;
                if (pairing != null)
                {
                    ctx.Response.ContentType = "text/html; charset=utf-8";
                    await ctx.Response.WriteAsync($"""
                        <!doctype html><html lang="ru"><meta charset="utf-8">
                        <meta name="viewport" content="width=device-width,initial-scale=1">
                        <title>FitVM</title>
                        <h1>FitVM</h1><h2>Подтвердите телефон</h2>
                        <p>Доступ закрыт. Покажите администратору адрес и код.</p>
                        <p>IPv4 телефона</p><h2>{ip}</h2>
                        <p>Код на 10 минут</p><h1>{pairing}</h1>
                        <p>После подтверждения откройте кабинет в этом же браузере.</p>
                        <a href="/Club">Открыть кабинет</a></html>
                        """);
                }
                else await ctx.Response.WriteAsync($"Доступ закрыт. Адрес {ip}. Обратитесь к администратору клуба.");
            }
            status = ctx.Response.StatusCode;
        }
        finally
        {
            var handler = req.Query["handler"].ToString();
            var action = $"{req.Method} {req.Path}" + (handler == "" ? "" : $" · {handler}");
            var result = ctx.Items["result"] as string ?? (status switch
            {
                403 => "Отказ в доступе", >= 400 => "Ошибка", _ => "Успешно"
            });
            await using var c = await db.OpenConnectionAsync();
            await c.ExecuteAsync("""
                INSERT INTO audit(ip,actor,action,status,result,client) VALUES (@ip,@actor,@action,@status,@result,@client)
                """, new { ip, actor = admin ? "ВМ" : member ?? "Гость", action, status, result, client });
        }
    }
}
