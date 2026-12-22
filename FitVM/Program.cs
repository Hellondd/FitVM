using FitVM;
using Npgsql;

System.Globalization.CultureInfo.DefaultThreadCurrentCulture = new System.Globalization.CultureInfo("ru-RU");
var builder = WebApplication.CreateBuilder(args);
var connection = builder.Configuration.GetConnectionString("Club")
    ?? throw new InvalidOperationException("Укажите ConnectionStrings__Club");
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connection));
builder.Services.AddRazorPages();

var app = builder.Build();
await Club.Initialize(app.Services.GetRequiredService<NpgsqlDataSource>(), app.Environment.ContentRootPath);
app.UseMiddleware<Gate>();
app.UseStaticFiles();
app.MapRazorPages();
app.Run();


