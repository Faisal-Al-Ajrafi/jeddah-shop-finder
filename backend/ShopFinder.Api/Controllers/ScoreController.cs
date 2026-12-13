using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc;
using Oracle.ManagedDataAccess.Client;
using ShopFinder.Api.Data;
using ShopFinder.Core;

namespace ShopFinder.Api.Controllers;

[ApiController]
[Route("api/score")]
public sealed class ScoreController(OracleDb db) : ControllerBase
{
    private static readonly string[] AnchorKeys = ["mall", "hospital", "university", "school", "clinic", "mosque", "office"];

    /// <summary>
    /// GET /api/score?district=12&amp;category=pharmacy
    /// Returns { hexes: FeatureCollection (score, scoreN, rank, metrics), top5: [...] }.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] long district, [FromQuery] string category,
        [FromQuery] double? wDemand, [FromQuery] double? wCompetition, [FromQuery] double? wAccess,
        CancellationToken ct)
    {
        if (!Categories.IsBusiness(category))
            return BadRequest(new { error = $"Unknown category '{category}'." });

        var metrics = new List<HexMetrics>();
        var extra = new Dictionary<string, (double Lon, double Lat, string? RoadName, string GeoJson)>();

        await using (var conn = await db.OpenAsync(ct))
        await using (var cmd = new OracleCommand(OracleDb.Sql("ScoreQuery"), conn) { BindByName = true, InitialLOBFetchSize = -1 })
        {
            cmd.Parameters.Add("district_id", OracleDbType.Int64).Value = district;
            cmd.Parameters.Add("category", OracleDbType.Varchar2).Value = category;
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var h3 = r.GetString(r.GetOrdinal("H3"));
                var anchors = AnchorKeys.ToDictionary(k => k, k => Convert.ToInt32(r[$"{k.ToUpperInvariant()}_N"]));
                var roadM = r["ROAD_M"] is DBNull ? (double?)null : Convert.ToDouble(r["ROAD_M"]);
                metrics.Add(new HexMetrics(
                    h3,
                    r["POPULATION"] is DBNull ? 0 : Convert.ToDouble(r["POPULATION"]),
                    anchors,
                    Convert.ToInt32(r["COMPETITORS"]),
                    roadM));
                extra[h3] = (Convert.ToDouble(r["LON"]), Convert.ToDouble(r["LAT"]),
                             r["ROAD_NAME"] as string, r.GetString(r.GetOrdinal("GEOJSON")));
            }
        }

        if (metrics.Count == 0)
            return NotFound(new { error = "No hexagons found for this district." });

        var weights = new ScoreWeights(
            wDemand ?? ScoreWeights.Default.Demand,
            wCompetition ?? ScoreWeights.Default.Competition,
            wAccess ?? ScoreWeights.Default.Access).Normalised();
        var scores = ScoreCalculator.Score(metrics, weights);

        var features = new JsonArray();
        foreach (var s in scores)
        {
            var e = extra[s.Metrics.H3];
            features.Add(new JsonObject
            {
                ["type"] = "Feature",
                ["id"] = s.Metrics.H3,
                ["properties"] = Props(s, weights, e.Lon, e.Lat, e.RoadName),
                ["geometry"] = JsonNode.Parse(e.GeoJson),
            });
        }

        var top5 = new JsonArray(scores.Take(5)
            .Select(s => (JsonNode)Props(s, weights, extra[s.Metrics.H3].Lon, extra[s.Metrics.H3].Lat, extra[s.Metrics.H3].RoadName))
            .ToArray());

        return Ok(new JsonObject
        {
            ["district"] = district,
            ["category"] = category,
            ["weights"] = new JsonObject
            {
                ["demand"] = Math.Round(weights.Demand, 3),
                ["competition"] = Math.Round(weights.Competition, 3),
                ["access"] = Math.Round(weights.Access, 3),
            },
            ["hexes"] = new JsonObject { ["type"] = "FeatureCollection", ["features"] = features },
            ["top5"] = top5,
        });
    }

    private static JsonObject Props(HexScore s, ScoreWeights w, double lon, double lat, string? roadName) => new()
    {
        // raw score lies in [-competition, demand + access]; shifting by the competition weight
        // gives a fixed 0..1 scale that does not depend on the other hexagons in the district
        ["scoreAbs"] = Math.Round(Math.Clamp(s.Score + w.Competition, 0, 1), 3),
        ["h3"] = s.Metrics.H3,
        ["rank"] = s.Rank,
        ["score"] = s.Score,
        ["scoreN"] = s.ScoreN,
        ["demandN"] = Math.Round(s.DemandN, 3),
        ["competitionN"] = Math.Round(s.CompetitionN, 3),
        ["accessN"] = Math.Round(s.AccessN, 3),
        ["population"] = Math.Round(s.Metrics.Population),
        ["competitors"] = s.Metrics.Competitors,
        ["anchorWeight"] = s.AnchorWeight,
        ["anchors"] = new JsonObject(s.Metrics.Anchors.Select(a => KeyValuePair.Create(a.Key, (JsonNode?)a.Value))),
        ["roadMeters"] = s.Metrics.RoadMeters is { } m ? Math.Round(m) : null,
        ["roadName"] = roadName,
        ["lon"] = lon,
        ["lat"] = lat,
    };
}
