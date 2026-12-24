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
    public const string MemberByIp = "SELECT member FROM devices WHERE ip=@ip AND NOT blocked AND expires > now()";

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
        string? member = null;
        if (allowed && !admin)
        {
            await using var c = await db.OpenConnectionAsync();
            member = await c.QuerySingleOrDefaultAsync<string>(MemberByIp, new { ip });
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
                await ctx.Response.WriteAsync($"Доступ закрыт. Адрес {ip}. Обратитесь к администратору клуба.");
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
                INSERT INTO audit(ip,actor,action,status,result) VALUES (@ip,@actor,@action,@status,@result)
                """, new { ip, actor = admin ? "ВМ" : member ?? "Гость", action, status, result });
        }
    }
}
