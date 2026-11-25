using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using WarehouseApp.Data;

namespace WarehouseApp.Api;

/// <summary>
/// Read-only API for the Sami operations system (دستیار سامی), phase A of the contract in
/// sami-ops/SAMI_Architecture_v1.md §6. No endpoint here changes data.
///
/// Security: every request needs header X-Api-Key equal to OpsApi:Key (env OPS_API_KEY). Without a configured
/// key the API answers 404, i.e. it is off. Meant for the internal Docker network only — do not publish it
/// through the public reverse proxy.
/// </summary>
public static class OpsApi
{
    private const int MaxPageSize = 200;

    public static IEndpointRouteBuilder MapOpsApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/v1").AddEndpointFilter(RequireKey);

        api.MapGet("/warehouses", async (IDbContextFactory<AppDbContext> f) =>
        {
            await using var db = await f.CreateDbContextAsync();
            var items = await db.Warehouses.AsNoTracking().Where(w => w.IsActive).OrderBy(w => w.Code)
                .Select(w => new { id = w.Id, code = w.Code, name = w.Name }).ToListAsync();
            return Results.Ok(new { items, total = items.Count });
        });

        api.MapGet("/materials", async (IDbContextFactory<AppDbContext> f, string? search, int? groupId, bool? active, int? page, int? pageSize) =>
        {
            await using var db = await f.CreateDbContextAsync();
            var (p, size) = Paging(page, pageSize);
            var q = db.Materials.AsNoTracking().AsQueryable();
            if (active ?? true) q = q.Where(m => m.IsActive);
            if (groupId is { } g) q = q.Where(m => m.GroupId == g);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var s = Normalize(search);
                q = q.Where(m => m.Name.Contains(s) || m.Code.Contains(s));
            }
            var total = await q.CountAsync();
            var rows = await q.OrderBy(m => m.Code).Skip((p - 1) * size).Take(size)
                .Select(m => new { m.Id, m.Code, m.Name, m.GroupId, Group = m.Group != null ? m.Group.Name : null, m.StockUnitName, m.RecipeUnitName, m.MinStockLevel })
                .ToListAsync();
            var ids = rows.Select(r => r.Id).ToList();
            var units = await Units(db, ids);
            var items = rows.Select(r => new
            {
                id = r.Id, code = r.Code, name = r.Name, groupId = r.GroupId, groupName = r.Group,
                stockUnit = r.StockUnitName, recipeUnit = r.RecipeUnitName, minStock = r.MinStockLevel,
                units = units.GetValueOrDefault(r.Id) ?? [],
            });
            return Results.Ok(new { items, page = p, pageSize = size, total });
        });

        api.MapGet("/materials/{id:int}", async (IDbContextFactory<AppDbContext> f, int id) =>
        {
            await using var db = await f.CreateDbContextAsync();
            var m = await db.Materials.AsNoTracking().Where(x => x.Id == id)
                .Select(x => new { x.Id, x.Code, x.Name, x.GroupId, Group = x.Group != null ? x.Group.Name : null, x.StockUnitName, x.RecipeUnitName, x.MinStockLevel, x.IsActive })
                .FirstOrDefaultAsync();
            if (m is null) return Problem(404, "material_not_found", "کالا پیدا نشد.");
            var units = await Units(db, [id]);
            return Results.Ok(new
            {
                id = m.Id, code = m.Code, name = m.Name, groupId = m.GroupId, groupName = m.Group, stockUnit = m.StockUnitName,
                recipeUnit = m.RecipeUnitName, minStock = m.MinStockLevel, isActive = m.IsActive, units = units.GetValueOrDefault(id) ?? [],
            });
        });

        // Recorded stock per warehouse, in each material's stock unit. This is the software's number, not a physical count.
        api.MapGet("/stock", async (IDbContextFactory<AppDbContext> f, string? materialIds, int? warehouseId) =>
        {
            var ids = (materialIds ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(x => int.TryParse(x, out var v) ? v : (int?)null).Where(v => v != null).Select(v => v!.Value).Distinct().Take(MaxPageSize).ToList();
            if (ids.Count == 0) return Problem(400, "validation_error", "materialIds لازم است (مثلاً materialIds=12,15).");

            await using var db = await f.CreateDbContextAsync();
            var q = db.WarehouseStocks.AsNoTracking().Where(s => ids.Contains(s.MaterialId));
            if (warehouseId is { } w) q = q.Where(s => s.WarehouseId == w);
            var stock = await q.Select(s => new
            {
                s.MaterialId, s.WarehouseId, WarehouseCode = s.Warehouse!.Code, WarehouseName = s.Warehouse.Name,
                s.Quantity, StockUnit = s.Material!.StockUnitName,
            }).ToListAsync();

            var last = await db.InventoryTransactions.AsNoTracking().Where(t => ids.Contains(t.MaterialId))
                .GroupBy(t => new { t.MaterialId, t.WarehouseId })
                .Select(g => new { g.Key.MaterialId, g.Key.WarehouseId, At = g.Max(t => t.TransactionDate) })
                .ToListAsync();

            var items = stock.Select(s => new
            {
                materialId = s.MaterialId, warehouseId = s.WarehouseId, warehouseCode = s.WarehouseCode, warehouseName = s.WarehouseName,
                quantity = s.Quantity, stockUnit = s.StockUnit,
                // Stored as the warehouse server's local clock (UTC inside Docker), returned unchanged.
                lastTransactionAt = last.FirstOrDefault(l => l.MaterialId == s.MaterialId && l.WarehouseId == s.WarehouseId)?.At,
            }).OrderBy(x => x.materialId).ThenBy(x => x.warehouseCode).ToList();
            return Results.Ok(new { items, total = items.Count });
        });

        api.MapGet("/recipes/by-dasht-item/{dashtItemId:int}", async (IDbContextFactory<AppDbContext> f, int dashtItemId) =>
        {
            await using var db = await f.CreateDbContextAsync();
            var r = await db.Recipes.AsNoTracking().Where(x => x.DashtItemId == dashtItemId && x.IsActive)
                .Select(x => new
                {
                    x.Id, x.Name, x.BakingLossPercent, x.PieceWeightGrams,
                    Ingredients = x.Ingredients.Select(i => new { i.MaterialId, Code = i.Material!.Code, Name = i.Material.Name, i.Quantity, i.UnitName }).ToList(),
                }).FirstOrDefaultAsync();
            if (r is null) return Problem(404, "recipe_not_found", "برای این کالای دشت رسپی ثبت نشده است.");
            return Results.Ok(new
            {
                recipeId = r.Id, name = r.Name, dashtItemId, bakingLossPercent = r.BakingLossPercent, pieceWeightGrams = r.PieceWeightGrams,
                ingredients = r.Ingredients.Select(i => new { materialId = i.MaterialId, code = i.Code, name = i.Name, quantity = i.Quantity, unit = i.UnitName }),
            });
        });

        return app;
    }

    private static async ValueTask<object?> RequireKey(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        var http = ctx.HttpContext;
        var correlation = http.Request.Headers["X-Correlation-Id"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(correlation) || correlation.Length > 64) correlation = Guid.NewGuid().ToString("N");
        http.Response.Headers["X-Correlation-Id"] = correlation;

        var expected = http.RequestServices.GetRequiredService<IConfiguration>()["OpsApi:Key"];
        if (string.IsNullOrWhiteSpace(expected)) return Results.NotFound(); // API switched off
        var given = http.Request.Headers["X-Api-Key"].FirstOrDefault() ?? "";
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(given), Encoding.UTF8.GetBytes(expected)))
            return Problem(401, "unauthorized", "کلید API نامعتبر است.");

        var log = http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("OpsApi");
        log.LogInformation("ops-api {Method} {Path} corr={Correlation}", http.Request.Method, http.Request.Path, correlation);
        return await next(ctx);
    }

    private static async Task<Dictionary<int, List<object>>> Units(AppDbContext db, List<int> materialIds) =>
        (await db.MaterialUnitConversions.AsNoTracking().Where(u => materialIds.Contains(u.MaterialId) && u.IsActive && !u.IsLegacyStockUnit)
            .Select(u => new { u.MaterialId, u.UnitName, u.PerStockUnit, u.IsApproximate }).ToListAsync())
        .GroupBy(u => u.MaterialId)
        .ToDictionary(g => g.Key, g => g.Select(u => (object)new { name = u.UnitName, perStockUnit = u.PerStockUnit, approximate = u.IsApproximate }).ToList());

    private static (int Page, int Size) Paging(int? page, int? pageSize) =>
        (Math.Max(1, page ?? 1), Math.Clamp(pageSize ?? 50, 1, MaxPageSize));

    private static string Normalize(string s) => s.Trim().Replace('ي', 'ی').Replace('ك', 'ک');

    private static IResult Problem(int status, string code, string detail) =>
        Results.Problem(statusCode: status, title: code, detail: detail, extensions: new Dictionary<string, object?> { ["code"] = code });
}
