using ShopFinder.Core;

namespace ShopFinder.Tests;

public class ScoreCalculatorTests
{
    private static Dictionary<string, int> Anchors(int malls = 0, int schools = 0, int mosques = 0) =>
        new() { ["mall"] = malls, ["school"] = schools, ["mosque"] = mosques };

    // Fixture: five hexes in one imaginary district
    private static readonly HexMetrics[] Fixture =
    [
        new("hex-busy-empty",   9000, Anchors(1, 2, 3), Competitors: 0, RoadMeters: 80),   // high demand, no competitors
        new("hex-busy-crowded", 9500, Anchors(1, 2, 3), Competitors: 8, RoadMeters: 60),   // same demand, crowded
        new("hex-quiet",         500, Anchors(0, 0, 1), Competitors: 0, RoadMeters: 900),  // nobody lives here
        new("hex-mid",          4000, Anchors(0, 1, 1), Competitors: 2, RoadMeters: 300),
        new("hex-no-road",      3000, Anchors(0, 0, 0), Competitors: 1, RoadMeters: null),
    ];

    [Fact]
    public void High_population_and_no_competitors_ranks_first()
    {
        var result = ScoreCalculator.Score(Fixture);
        Assert.Equal("hex-busy-empty", result[0].Metrics.H3);
        Assert.Equal(1, result[0].Rank);
    }

    [Fact]
    public void Competitors_push_a_hex_down()
    {
        var result = ScoreCalculator.Score(Fixture).ToDictionary(s => s.Metrics.H3);
        Assert.True(result["hex-busy-empty"].Score > result["hex-busy-crowded"].Score);
    }

    [Fact]
    public void Ranks_are_1_to_n_and_sorted_by_score()
    {
        var result = ScoreCalculator.Score(Fixture);
        Assert.Equal(Enumerable.Range(1, Fixture.Length), result.Select(r => r.Rank));
        Assert.True(result.Zip(result.Skip(1)).All(p => p.First.Score >= p.Second.Score));
    }

    [Fact]
    public void ScoreN_spans_0_to_1()
    {
        var result = ScoreCalculator.Score(Fixture);
        Assert.Equal(1.0, result.Max(r => r.ScoreN), 3);
        Assert.Equal(0.0, result.Min(r => r.ScoreN), 3);
    }

    [Fact]
    public void Missing_road_counts_as_worst_access()
    {
        var result = ScoreCalculator.Score(Fixture).Single(s => s.Metrics.H3 == "hex-no-road");
        Assert.Equal(0.0, result.AccessN, 3);
    }

    [Fact]
    public void Identical_hexes_do_not_produce_NaN()
    {
        var same = Enumerable.Range(0, 3)
            .Select(i => new HexMetrics($"h{i}", 100, Anchors(), 1, 200))
            .ToArray();
        var result = ScoreCalculator.Score(same);
        Assert.All(result, r => Assert.False(double.IsNaN(r.Score) || double.IsNaN(r.ScoreN)));
    }

    [Theory]
    [InlineData(0, 0.0)]
    [InlineData(1, 0.2)]
    [InlineData(3, 0.6)]
    [InlineData(5, 1.0)]
    [InlineData(12, 1.0)]
    public void Competition_uses_a_fixed_scale(int competitors, double expected) =>
        Assert.Equal(expected, ScoreCalculator.CompetitionPenalty(competitors), 3);

    [Fact]
    public void One_competitor_is_not_the_worst_case()
    {
        // In a district where the most anyone has is one competitor, that hex must not get the full penalty.
        var hexes = new[]
        {
            new HexMetrics("busy-one-cafe", 3340, Anchors(1, 0, 1), 1, 670),
            new HexMetrics("quiet-no-cafe", 1200, Anchors(), 0, 670),
        };
        var r = ScoreCalculator.Score(hexes).Single(s => s.Metrics.H3 == "busy-one-cafe");
        Assert.Equal(0.2, r.CompetitionN, 3);
        Assert.Equal(1, r.Rank);
    }

    [Fact]
    public void Weights_are_scaled_to_sum_to_one()
    {
        var w = new ScoreWeights(90, 70, 40).Normalised();
        Assert.Equal(0.45, w.Demand, 3);
        Assert.Equal(0.35, w.Competition, 3);
        Assert.Equal(0.20, w.Access, 3);
        Assert.Equal(ScoreWeights.Default.Normalised(), new ScoreWeights(0, 0, 0).Normalised());
    }

    [Fact]
    public void Competition_only_weight_ranks_the_emptiest_hex_first()
    {
        var r = ScoreCalculator.Score(Fixture, new ScoreWeights(0, 100, 0));
        Assert.Equal(0, r[0].Metrics.Competitors);
        Assert.Equal("hex-busy-crowded", r[^1].Metrics.H3);
    }

    [Fact]
    public void Default_weights_match_the_original_formula()
    {
        var a = ScoreCalculator.Score(Fixture);
        var b = ScoreCalculator.Score(Fixture, new ScoreWeights(45, 35, 20));
        Assert.Equal(a.Select(x => x.Score), b.Select(x => x.Score));
    }

    [Fact]
    public void Empty_input_returns_empty() => Assert.Empty(ScoreCalculator.Score([]));
}

public class CategoriesTests
{
    [Theory]
    [InlineData("amenity", "pharmacy", "pharmacy")]
    [InlineData("shop", "convenience", "grocery")]
    [InlineData("shop", "hairdresser", "barber")]
    [InlineData("amenity", "place_of_worship", "mosque")]
    [InlineData("office", "company", "office")]
    [InlineData("amenity", "bench", null)]
    public void Classifies_osm_tags(string tag, string value, string? expected) =>
        Assert.Equal(expected, Categories.Classify(new Dictionary<string, string?> { [tag] = value }));

    [Fact]
    public void Business_wins_over_anchor()
    {
        // a pharmacy mapped on a commercial building is still a pharmacy
        var tags = new Dictionary<string, string?> { ["building"] = "commercial", ["amenity"] = "pharmacy" };
        Assert.Equal("pharmacy", Categories.Classify(tags));
    }
}
