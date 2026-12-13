using ShopFinder.Api.Data;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddSingleton<OracleDb>();
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins(builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? ["http://localhost:5173"])
    .AllowAnyHeader()
    .AllowAnyMethod()));

var app = builder.Build();

// Return the real error text (e.g. ORA-xxxxx) as JSON so the UI can show it.
app.UseExceptionHandler(e => e.Run(async ctx =>
{
    var ex = ctx.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>()?.Error;
    app.Logger.LogError(ex, "Request failed");
    ctx.Response.StatusCode = 500;
    await ctx.Response.WriteAsJsonAsync(new { error = ex?.Message ?? "Unknown error" });
}));
app.UseCors();

// Serve the built front end from wwwroot (Windows Server / IIS: one site for UI + API).
// In development wwwroot is empty and Vite serves the UI instead.
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapControllers();
app.MapGet("/api/health", async (OracleDb db) =>
{
    try { await db.PingAsync(); return Results.Ok(new { status = "ok" }); }
    catch (Exception ex) { return Results.Problem(ex.Message, statusCode: 503); }
});

// Any non-API path (e.g. a refresh on a deep link) returns the app's index.html.
app.MapFallbackToFile("index.html");

app.Run();
