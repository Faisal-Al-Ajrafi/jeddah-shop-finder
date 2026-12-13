using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc;
using Oracle.ManagedDataAccess.Client;
using ShopFinder.Api.Data;

namespace ShopFinder.Api.Controllers;

[ApiController]
[Route("api/districts")]
public sealed class DistrictsController(OracleDb db) : ControllerBase
{
    /// <summary>GeoJSON FeatureCollection of districts (id, nameAr, nameEn).</summary>
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        await using var conn = await db.OpenAsync(ct);
        await using var cmd = new OracleCommand(OracleDb.Sql("Districts"), conn) { InitialLOBFetchSize = -1 };
        await using var r = await cmd.ExecuteReaderAsync(ct);

        var features = new JsonArray();
        while (await r.ReadAsync(ct))
        {
            features.Add(new JsonObject
            {
                ["type"] = "Feature",
                ["id"] = r.GetInt64(0),
                ["properties"] = new JsonObject
                {
                    ["id"] = r.GetInt64(0),
                    ["nameAr"] = r.IsDBNull(1) ? null : r.GetString(1),
                    ["nameEn"] = r.IsDBNull(2) ? null : r.GetString(2),
                },
                ["geometry"] = r.IsDBNull(3) ? null : JsonNode.Parse(r.GetString(3)),
            });
        }
        return Ok(new JsonObject { ["type"] = "FeatureCollection", ["features"] = features });
    }
}
