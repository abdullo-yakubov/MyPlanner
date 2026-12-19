using MyPlanner.Application;
using MyPlanner.Application.Abstractions;
using MyPlanner.Infrastructure;
using MyPlanner.Infrastructure.Persistence;
using MyPlanner.SharedUI;
using MyPlanner.WebPreview;

// Локальный предпросмотр SharedUI в браузере. Не часть приложения: данные лежат во временной базе.
var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseStaticWebAssets();

var dbPath = Path.Combine(Path.GetTempPath(), "myplanner-preview", "myplanner.db");
Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddApplication();
builder.Services.AddInfrastructure(dbPath);
builder.Services.AddSharedUI();
builder.Services.AddSingleton<ISecureStorage, PreviewSecureStorage>();
builder.Services.AddSingleton<IConnectivityService, PreviewConnectivity>();

var app = builder.Build();

await app.Services.GetRequiredService<SchemaMigrator>().MigrateAsync(CancellationToken.None);

app.UseStaticFiles();
app.UseAntiforgery();
app.MapRazorComponents<App>()
    .AddAdditionalAssemblies(typeof(Routes).Assembly)
    .AddInteractiveServerRenderMode();

app.Run();
