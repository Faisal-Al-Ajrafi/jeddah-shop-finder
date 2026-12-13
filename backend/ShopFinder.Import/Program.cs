// ShopFinder.Import — loads data/out/*.geojsonl (from prepare.ps1) into Oracle.
// Usage: dotnet run --project ShopFinder.Import -- [dataDir] [connectionString]
using System.Text.Json;
using NetTopologySuite.Features;
using NetTopologySuite.IO.Converters;
using Oracle.ManagedDataAccess.Client;
using ShopFinder.Core;

var dataDir = args.Length > 0 ? args[0] : Path.Combine("..", "..", "data", "out");
var connStr = args.Length > 1 ? args[1]
    : Environment.GetEnvironmentVariable("SHOPFINDER_ORACLE")
      ?? "User Id=shopfinder;Password=ShopFinder_123;Data Source=localhost:1521/FREEPDB1";

var json = new JsonSerializerOptions { Converters = { new GeoJsonConverterFactory() } };

await using var conn = new OracleConnection(connStr);
await conn.OpenAsync();
Console.WriteLine($"Connected. Loading from {Path.GetFullPath(dataDir)}");

foreach (var t in new[] { "POIS", "ROADS", "DISTRICTS", "HEXES" })
    await Exec($"TRUNCATE TABLE {t}");

// Hexes: h3, population
await Load("hexes.geojsonl",
    "INSERT INTO hexes (h3, population, geom) VALUES (:a, :b, SDO_GEOMETRY(:wkt, 4326))",
    f => [Str(f, "h3"), Num(f, "population") ?? 0]);

// POIs: classify with the C# category map; skip anything that is not a known category
foreach (var file in new[] { "pois_points.geojsonl", "pois_polys.geojsonl" })
    await Load(file,
        "INSERT INTO pois (osm_id, category, name, geom) VALUES (:a, :b, :c, SDO_GEOMETRY(:wkt, 4326))",
        f =>
        {
            var tags = new Dictionary<string, string?>
            {
                ["amenity"] = Str(f, "amenity"), ["shop"] = Str(f, "shop"), ["office"] = Str(f, "office"),
                ["building"] = Str(f, "building"), ["healthcare"] = Str(f, "healthcare"),
            };
            var cat = Categories.Classify(tags);
            return cat is null ? null : [OsmId(f), cat, Str(f, "name_ar") ?? Str(f, "name")];
        });

await Load("roads.geojsonl",
    "INSERT INTO roads (osm_id, highway, name, geom) VALUES (:a, :b, :c, SDO_GEOMETRY(:wkt, 4326))",
    f => [OsmId(f), Str(f, "highway") ?? "unknown", Str(f, "name")]);

await Load("districts.geojsonl",
    "INSERT INTO districts (osm_id, name_ar, name_en, geom) VALUES (:a, :b, :c, SDO_GEOMETRY(:wkt, 4326))",
    f =>
    {
        var ar = Str(f, "name_ar") ?? Str(f, "name");
        return ar is null && Str(f, "name_en") is null ? null : [OsmId(f), ar, Str(f, "name_en")];
    });

// Repair any invalid polygons (common in OSM boundaries), drop duplicates by name, refresh stats.
await Exec("""
    UPDATE districts SET geom = SDO_UTIL.RECTIFY_GEOMETRY(geom, 0.05)
    WHERE SDO_GEOM.VALIDATE_GEOMETRY_WITH_CONTEXT(geom, 0.05) <> 'TRUE'
    """);
await Exec("""
    DELETE FROM districts d WHERE ROWID NOT IN (
      SELECT MIN(ROWID) KEEP (DENSE_RANK FIRST ORDER BY SDO_GEOM.SDO_AREA(geom, 0.05) DESC)
      FROM districts GROUP BY NVL(name_ar, name_en))
    """);
// Not places to open a shop: airport, naval base, seaport.
await Exec("""
    DELETE FROM districts WHERE name_en IN
      ('King Abdulaziz International Airport', 'King Faisal Naval Base', 'Jeddah Eslamic Seaport')
    """);
// Keep only districts that contain populated hexagons (drops other cities and empty areas).
// Driven from the small hexagons (ORDERED) so huge polygons are not used as query windows.
await Exec("""
    DELETE FROM districts WHERE id NOT IN (
      SELECT /*+ ORDERED */ DISTINCT d.id FROM hexes h, districts d
      WHERE SDO_ANYINTERACT(d.geom, h.geom) = 'TRUE')
    """);
await Exec("BEGIN DBMS_STATS.GATHER_SCHEMA_STATS(USER); END;");

foreach (var t in new[] { "HEXES", "POIS", "ROADS", "DISTRICTS" })
{
    await using var c = new OracleCommand($"SELECT COUNT(*) FROM {t}", conn);
    Console.WriteLine($"{t,-10} {await c.ExecuteScalarAsync(),8} rows");
}
return 0;

// ---------------------------------------------------------------------------

async Task Load(string fileName, string sql, Func<IFeature, object?[]?> map)
{
    var path = Path.Combine(dataDir, fileName);
    if (!File.Exists(path)) { Console.WriteLine($"skip {fileName} (not found)"); return; }

    const int batch = 500;
    var rows = new List<(object?[] Values, string Wkt)>(batch);
    int total = 0, skipped = 0;

    foreach (var line in File.ReadLines(path))
    {
        var trimmed = line.TrimStart('\u001e').Trim();          // GeoJSONSeq may use RS separators
        if (trimmed.Length == 0) continue;
        var f = JsonSerializer.Deserialize<IFeature>(trimmed, json);
        if (f?.Geometry is null || f.Geometry.IsEmpty) { skipped++; continue; }
        var values = map(f);
        if (values is null) { skipped++; continue; }
        rows.Add((values, f.Geometry.AsText()));
        if (rows.Count == batch) { total += await Flush(sql, rows); rows.Clear(); }
    }
    total += await Flush(sql, rows);
    Console.WriteLine($"{fileName,-22} inserted {total}, skipped {skipped}");
}

async Task<int> Flush(string sql, List<(object?[] Values, string Wkt)> rows)
{
    // Row-by-row inside one transaction per batch: WKT is bound as a CLOB because
    // district polygons can be far longer than the 4000-byte VARCHAR2 limit.
    if (rows.Count == 0) return 0;
    string[] names = ["a", "b", "c"];
    await using var tx = conn.BeginTransaction();
    await using var cmd = new OracleCommand(sql, conn) { BindByName = true, Transaction = tx };
    var nCols = rows[0].Values.Length;
    for (var c = 0; c < nCols; c++)
        cmd.Parameters.Add(new OracleParameter(names[c], rows[0].Values[c] is double ? OracleDbType.Double : OracleDbType.NVarchar2));
    cmd.Parameters.Add(new OracleParameter("wkt", OracleDbType.Clob));

    var n = 0;
    foreach (var (values, wkt) in rows)
    {
        for (var c = 0; c < nCols; c++) cmd.Parameters[c].Value = values[c] ?? DBNull.Value;
        cmd.Parameters[nCols].Value = wkt;
        n += await cmd.ExecuteNonQueryAsync();
    }
    await tx.CommitAsync();
    return n;
}

async Task Exec(string sql)
{
    await using var cmd = new OracleCommand(sql, conn);
    await cmd.ExecuteNonQueryAsync();
}

static string? Str(IFeature f, string name)
{
    if (f.Attributes is null || !f.Attributes.Exists(name)) return null;
    var v = f.Attributes[name]?.ToString();
    return string.IsNullOrWhiteSpace(v) ? null : v;
}

static double? Num(IFeature f, string name) =>
    double.TryParse(Str(f, name), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : null;

static string? OsmId(IFeature f) =>
    Str(f, "osm_id") ?? (Str(f, "osm_way_id") is { } w ? $"w{w}" : null);
