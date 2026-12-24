using FitVM;
using Npgsql;

System.Globalization.CultureInfo.DefaultThreadCurrentCulture = new System.Globalization.CultureInfo("ru-RU");
var builder = WebApplication.CreateBuilder(args);
var connection = builder.Configuration.GetConnectionString("Club")
    ?? throw new InvalidOperationException("Укажите ConnectionStrings__Club");
var onlyIp = builder.Configuration["AllowedPhoneIp"];
if (onlyIp != null && !ExcelReader.IPv4(onlyIp))
    throw new InvalidOperationException("AllowedPhoneIp должен быть одним IPv4 телефона.");
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connection));
builder.Services.AddRazorPages();

var app = builder.Build();
await Club.Initialize(app.Services.GetRequiredService<NpgsqlDataSource>(), app.Environment.ContentRootPath);
app.UseMiddleware<Gate>();
app.UseStaticFiles();
app.MapRazorPages();
app.Run();
