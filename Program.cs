using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;
using WarehouseApp.Data;
using WarehouseApp.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorPages();
builder.Services.AddServerSideBlazor();

// Keys that encrypt the "remember me" token. Kept on a Docker volume so a redeploy does not sign everyone out.
var keysDir = Environment.GetEnvironmentVariable("DATA_PROTECTION_KEYS") ?? "/app/keys";
try
{
    Directory.CreateDirectory(keysDir);
    builder.Services.AddDataProtection().SetApplicationName("WarehouseApp").PersistKeysToFileSystem(new DirectoryInfo(keysDir));
}
catch (Exception ex) { Console.WriteLine($"Data protection keys stay in memory ({keysDir}: {ex.Message})"); }

// Behind nginx-proxy (internet access) the original scheme and client IP come in X-Forwarded-* headers.
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
    o.KnownNetworks.Clear();
    o.KnownProxies.Clear();
});

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
    ?? throw new InvalidOperationException("Connection string missing: set DB_CONNECTION in .env");

builder.Services.AddDbContextFactory<AppDbContext>(options =>
    options.UseSqlServer(connectionString));

builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<WarehouseService>();
builder.Services.AddScoped<PriceAnalysisService>();
builder.Services.AddScoped<DashboardAnalyticsService>();
builder.Services.Configure<SmsOptions>(builder.Configuration.GetSection("Sms"));
builder.Services.AddHttpClient("sms");
builder.Services.AddSingleton<LowStockSignal>();
builder.Services.AddScoped<SmsService>();
builder.Services.AddHostedService<SmsAlertWorker>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>();
    using var db = factory.CreateDbContext();
    DbInitializer.Initialize(db);
    DatabaseSchemaUpgrader.Upgrade(db);
}

if (!app.Environment.IsDevelopment())
    app.UseExceptionHandler("/Error");

app.UseForwardedHeaders();

// .apk is not a known static file type; without this the Android app download returns 404.
var contentTypes = new FileExtensionContentTypeProvider();
contentTypes.Mappings[".apk"] = "application/vnd.android.package-archive";
contentTypes.Mappings[".webmanifest"] = "application/manifest+json";
app.UseStaticFiles(new StaticFileOptions { ContentTypeProvider = contentTypes });

// Used by the Android app to decide between the local network and the internet address.
app.MapGet("/health", async (IDbContextFactory<AppDbContext> f) =>
{
    try { await using var db = await f.CreateDbContextAsync(); if (await db.Database.CanConnectAsync()) return Results.Text("Healthy"); }
    catch (Exception) { }
    return Results.Text("Unhealthy", statusCode: 503);
});
// Android app download page.
app.MapGet("/app", (IWebHostEnvironment env) => Results.File(Path.Combine(env.WebRootPath, "app", "index.html"), "text/html; charset=utf-8"));
app.UseRouting();
app.MapBlazorHub();
app.MapFallbackToPage("/_Host");

app.Run();
