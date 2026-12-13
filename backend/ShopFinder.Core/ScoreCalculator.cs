namespace ShopFinder.Core;

/// <summary>Raw numbers for one hexagon, as returned by Scoring/ScoreQuery.sql.</summary>
public sealed record HexMetrics(
    string H3,
    double Population,
    IReadOnlyDictionary<string, int> Anchors,   // anchor category -> count within 500 m
    int Competitors,                            // same-category POIs within 500 m
    double? RoadMeters);                        // distance to nearest main road (null = no road found)

public sealed record HexScore(
    HexMetrics Metrics,
    double AnchorWeight,
    double DemandN,
    double CompetitionN,
    double AccessN,
    double Score,      // 0.45·demand − 0.35·competition + 0.20·access  (range −0.35 … 0.65)
    double ScoreN,     // Score min-max normalised within the district (0 … 1), used for colours
    int Rank);

/// <summary>Relative importance of the three factors. Any non-negative numbers; they are scaled to sum to 1.</summary>
public sealed record ScoreWeights(double Demand, double Competition, double Access)
{
    public static readonly ScoreWeights Default = new(45, 35, 20);

    /// <summary>Scaled to sum to 1; negatives become 0; all-zero falls back to the default.</summary>
    public ScoreWeights Normalised()
    {
        double d = Math.Max(Demand, 0), c = Math.Max(Competition, 0), a = Math.Max(Access, 0), sum = d + c + a;
        return sum <= 1e-9 ? Default.Normalised() : new(d / sum, c / sum, a / sum);
    }
}

/// <summary>
/// Normalises the raw metrics within a district and ranks hexagons.
/// Kept in C# (not SQL) so the formula is unit-tested without a database.
/// </summary>
public static class ScoreCalculator
{
    public const double WPopulation = 0.6, WAnchors = 0.4;   // split inside demand
    public const int CompetitorsForFullPenalty = 5;           // 5+ same-type shops within 500 m = full penalty

    public static IReadOnlyList<HexScore> Score(IReadOnlyList<HexMetrics> hexes, ScoreWeights? weights = null)
    {
        if (hexes.Count == 0) return [];
        var w = (weights ?? ScoreWeights.Default).Normalised();

        var anchorW = hexes.Select(h => h.Anchors.Sum(a => a.Value * Categories.AnchorWeight(a.Key))).ToArray();

        // Hexes with no road found get the worst observed distance.
        var maxRoad = hexes.Where(h => h.RoadMeters.HasValue).Select(h => h.RoadMeters!.Value).DefaultIfEmpty(0).Max();
        var road = hexes.Select(h => h.RoadMeters ?? maxRoad).ToArray();

        var popN  = MinMax(hexes.Select(h => h.Population).ToArray());
        var anchN = MinMax(anchorW);
        // Fixed scale, not min-max: one competitor is a small penalty everywhere,
        // instead of the "worst in the district" when the district maximum is 1.
        var compN = hexes.Select(h => CompetitionPenalty(h.Competitors)).ToArray();
        var roadN = MinMax(road);

        var raw = new double[hexes.Count];
        var demand = new double[hexes.Count];
        var access = new double[hexes.Count];
        for (var i = 0; i < hexes.Count; i++)
        {
            demand[i] = WPopulation * popN[i] + WAnchors * anchN[i];
            access[i] = 1 - roadN[i];                       // closer to a main road = better
            raw[i] = w.Demand * demand[i] - w.Competition * compN[i] + w.Access * access[i];
        }
        var scoreN = MinMax(raw);

        var ranked = Enumerable.Range(0, hexes.Count)
            .OrderByDescending(i => raw[i])
            .ThenByDescending(i => hexes[i].Population)
            .ThenBy(i => hexes[i].H3, StringComparer.Ordinal)
            .ToArray();
        var rank = new int[hexes.Count];
        for (var r = 0; r < ranked.Length; r++) rank[ranked[r]] = r + 1;

        return Enumerable.Range(0, hexes.Count)
            .Select(i => new HexScore(hexes[i], anchorW[i], demand[i], compN[i], access[i],
                                      Math.Round(raw[i], 4), Math.Round(scoreN[i], 4), rank[i]))
            .OrderBy(s => s.Rank)
            .ToList();
    }

    /// <summary>0 competitors = 0, 1 = 0.2, ... 5 or more = 1.</summary>
    public static double CompetitionPenalty(int competitors) =>
        Math.Min(Math.Max(competitors, 0), CompetitorsForFullPenalty) / (double)CompetitorsForFullPenalty;

    /// <summary>Min-max to 0..1. If every value is equal, all get 0 (the factor cannot tell hexes apart).</summary>
    public static double[] MinMax(double[] values)
    {
        if (values.Length == 0) return values;
        double min = values.Min(), max = values.Max(), range = max - min;
        return range <= 1e-12
            ? new double[values.Length]
            : values.Select(v => (v - min) / range).ToArray();
    }
}
