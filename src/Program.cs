using Microsoft.AspNetCore.Http.Json;
using PsstServer;

// Config lives at ~/.psst-server/appsettings.json — never overwritten by deploys
var configDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".psst-server");
Directory.CreateDirectory(configDir);

var builder = WebApplication.CreateSlimBuilder(args);
builder.Configuration.AddJsonFile(Path.Combine(configDir, "appsettings.json"), optional: true, reloadOnChange: false);

// Use snake_case JSON (e.g. created_at) and AOT-compatible source-gen serializer
builder.Services.ConfigureHttpJsonOptions(opts =>
{
    opts.SerializerOptions.TypeInfoResolverChain.Insert(0, AppJsonContext.Default);
    opts.SerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.SnakeCaseLower;
});

var dbPath = builder.Configuration["DbPath"]
    ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".psst-server", "secrets.db");

var dbDir = Path.GetDirectoryName(dbPath);
if (!string.IsNullOrEmpty(dbDir)) Directory.CreateDirectory(dbDir);

var apiKey = builder.Configuration["ApiKey"];

builder.Services.AddSingleton(_ => new SecretsDb(dbPath));

var app = builder.Build();

// Require X-Api-Key header on every request when ApiKey is configured
if (!string.IsNullOrEmpty(apiKey))
{
    app.Use(async (ctx, next) =>
    {
        if (!ctx.Request.Headers.TryGetValue("X-Api-Key", out var key) || key != apiKey)
        {
            ctx.Response.StatusCode = 401;
            await ctx.Response.WriteAsync("Unauthorized");
            return;
        }
        await next(ctx);
    });
}

// --- Vault management ---
// GET  /vaults           → list all vaults (excludes "default")
// POST /vaults/{vault}   → create vault
// DEL  /vaults/{vault}   → delete vault and all its secrets

var vaultsGroup = app.MapGroup("/vaults");

vaultsGroup.MapGet("/", (SecretsDb db) =>
    Results.Ok(db.ListVaults()));

vaultsGroup.MapPost("/{vault}", (SecretsDb db, string vault) =>
{
    db.CreateVault(vault);
    return Results.NoContent();
});

vaultsGroup.MapDelete("/{vault}", (SecretsDb db, string vault) =>
{
    if (vault == "default") return Results.BadRequest("Cannot delete the default vault.");
    db.DeleteVault(vault);
    return Results.NoContent();
});

// --- Vault-namespaced secret routes ---
// All secrets belong to a vault. Tags are stored as a JSON array string.

var vaultSecrets = app.MapGroup("/vaults/{vault}/secrets");

vaultSecrets.MapGet("/", (SecretsDb db, string vault, string? tags) =>
{
    // Optional ?tags=tag1,tag2 filter (OR logic)
    var filter = tags?.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
    return Results.Ok(db.List(vault, filter));
});

vaultSecrets.MapGet("/{name}", (SecretsDb db, string vault, string name) =>
{
    var secret = db.Get(vault, name);
    return secret is null ? Results.NotFound() : Results.Ok(secret);
});

vaultSecrets.MapPut("/{name}", (SecretsDb db, string vault, string name, SetSecretRequest req) =>
{
    db.Set(vault, name, req.Value, req.Tags ?? []);
    return Results.NoContent();
});

vaultSecrets.MapDelete("/{name}", (SecretsDb db, string vault, string name) =>
{
    var removed = db.Delete(vault, name);
    return removed ? Results.NoContent() : Results.NotFound();
});

vaultSecrets.MapPost("/{name}/tags", (SecretsDb db, string vault, string name, SetTagsRequest req) =>
{
    var ok = db.SetTags(vault, name, req.Tags);
    return ok ? Results.NoContent() : Results.NotFound();
});

// History is kept for the last 10 versions; returned newest-first
vaultSecrets.MapGet("/{name}/history", (SecretsDb db, string vault, string name) =>
    Results.Ok(db.GetHistory(vault, name)));

vaultSecrets.MapGet("/{name}/history/{version:int}", (SecretsDb db, string vault, string name, int version) =>
{
    var value = db.GetHistoryVersion(vault, name, version);
    return value is null ? Results.NotFound() : Results.Ok(new HistoryVersionResponse(value));
});

vaultSecrets.MapPost("/{name}/rollback", (SecretsDb db, string vault, string name, RollbackRequest req) =>
{
    var ok = db.Rollback(vault, name, req.Version);
    return ok ? Results.NoContent() : Results.NotFound();
});

vaultSecrets.MapDelete("/{name}/history", (SecretsDb db, string vault, string name) =>
{
    db.ClearHistory(vault, name);
    return Results.NoContent();
});

// --- Backward-compat routes: /secrets/* → "default" vault ---
// Kept so old psst clients without vault support continue to work

var secrets = app.MapGroup("/secrets");

secrets.MapGet("/", (SecretsDb db, string? tags) =>
{
    var filter = tags?.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
    return Results.Ok(db.List("default", filter));
});

secrets.MapGet("/{name}", (SecretsDb db, string name) =>
{
    var secret = db.Get("default", name);
    return secret is null ? Results.NotFound() : Results.Ok(secret);
});

secrets.MapPut("/{name}", (SecretsDb db, string name, SetSecretRequest req) =>
{
    db.Set("default", name, req.Value, req.Tags ?? []);
    return Results.NoContent();
});

secrets.MapDelete("/{name}", (SecretsDb db, string name) =>
{
    var removed = db.Delete("default", name);
    return removed ? Results.NoContent() : Results.NotFound();
});

secrets.MapPost("/{name}/tags", (SecretsDb db, string name, SetTagsRequest req) =>
{
    var ok = db.SetTags("default", name, req.Tags);
    return ok ? Results.NoContent() : Results.NotFound();
});

secrets.MapGet("/{name}/history", (SecretsDb db, string name) =>
    Results.Ok(db.GetHistory("default", name)));

secrets.MapGet("/{name}/history/{version:int}", (SecretsDb db, string name, int version) =>
{
    var value = db.GetHistoryVersion("default", name, version);
    return value is null ? Results.NotFound() : Results.Ok(new HistoryVersionResponse(value));
});

secrets.MapPost("/{name}/rollback", (SecretsDb db, string name, RollbackRequest req) =>
{
    var ok = db.Rollback("default", name, req.Version);
    return ok ? Results.NoContent() : Results.NotFound();
});

secrets.MapDelete("/{name}/history", (SecretsDb db, string name) =>
{
    db.ClearHistory("default", name);
    return Results.NoContent();
});

app.Run();
