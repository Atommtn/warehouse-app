using Microsoft.EntityFrameworkCore;
using WarehouseApp.Data;
using WarehouseApp.Services;
using WarehouseApp.Api;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorPages();
builder.Services.AddServerSideBlazor();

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
builder.Services.Configure<DashtItemOptions>(builder.Configuration.GetSection("DashtItems"));
builder.Services.AddHttpClient("dasht");
builder.Services.AddSingleton<DashtItemService>();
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

app.UseStaticFiles();
app.UseRouting();
app.MapBlazorHub();
app.MapOpsApi(); // read-only API for دستیار سامی (off unless OPS_API_KEY is set)
app.MapFallbackToPage("/_Host");

app.Run();
