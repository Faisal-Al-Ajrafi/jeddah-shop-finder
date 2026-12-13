using ShopFinder.Api.Data;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddSingleton<OracleDb>();
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins(builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? ["http://localhost:5173"])
    .AllowAnyHeader()
    .AllowAnyMethod()));

var app = builder.Build();

app.UseCors();
app.MapControllers();
app.MapGet("/api/health", async (OracleDb db) =>
{
    try { await db.PingAsync(); return Results.Ok(new { status = "ok" }); }
    catch (Exception ex) { return Results.Problem(ex.Message, statusCode: 503); }
});

app.Run();
