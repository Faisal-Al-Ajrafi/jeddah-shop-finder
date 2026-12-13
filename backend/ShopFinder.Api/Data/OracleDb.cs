using System.Reflection;
using Oracle.ManagedDataAccess.Client;

namespace ShopFinder.Api.Data;

/// <summary>Thin ADO.NET wrapper: opens pooled connections and loads the embedded .sql files.</summary>
public sealed class OracleDb(IConfiguration config)
{
    private readonly string _connStr = config.GetConnectionString("Oracle")
        ?? throw new InvalidOperationException("ConnectionStrings:Oracle is missing.");

    public async Task<OracleConnection> OpenAsync(CancellationToken ct = default)
    {
        var conn = new OracleConnection(_connStr);
        await conn.OpenAsync(ct);
        return conn;
    }

    public async Task PingAsync()
    {
        await using var conn = await OpenAsync();
        await using var cmd = new OracleCommand("SELECT 1 FROM dual", conn);
        await cmd.ExecuteScalarAsync();
    }

    private static readonly Dictionary<string, string> SqlCache = new();

    /// <summary>Reads Scoring/{name}.sql (embedded resource).</summary>
    public static string Sql(string name)
    {
        lock (SqlCache)
        {
            if (SqlCache.TryGetValue(name, out var s)) return s;
            var asm = Assembly.GetExecutingAssembly();
            var res = asm.GetManifestResourceNames().Single(n => n.EndsWith($".Scoring.{name}.sql", StringComparison.Ordinal));
            using var reader = new StreamReader(asm.GetManifestResourceStream(res)!);
            // ODP.NET rejects a trailing semicolon; strip comments-only lines are fine.
            s = reader.ReadToEnd().Trim().TrimEnd(';');
            return SqlCache[name] = s;
        }
    }
}
