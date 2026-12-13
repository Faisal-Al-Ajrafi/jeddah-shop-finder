namespace ShopFinder.Core;

/// <summary>A business type the user can score for, or an anchor that brings people to an area.</summary>
public sealed record Category(
    string Key,
    string LabelEn,
    string LabelAr,
    bool IsBusiness,
    double AnchorWeight,
    IReadOnlyList<(string Tag, string[] Values)> Matches);

/// <summary>
/// The single place that maps OSM tags to app categories.
/// ShopFinder.Import uses it to tag POIS.CATEGORY, the API uses it to validate input and weight anchors.
/// </summary>
public static class Categories
{
    private static (string, string[]) T(string tag, params string[] values) => (tag, values);

    public static readonly IReadOnlyList<Category> All =
    [
        // ---- Business types (competitors) ----
        new("cafe",       "Cafe",       "مقهى",        true, 0, [T("amenity", "cafe")]),
        new("restaurant", "Restaurant", "مطعم",        true, 0, [T("amenity", "restaurant", "fast_food")]),
        new("pharmacy",   "Pharmacy",   "صيدلية",      true, 0, [T("amenity", "pharmacy"), T("healthcare", "pharmacy"), T("shop", "chemist")]),
        new("grocery",    "Grocery",    "بقالة",       true, 0, [T("shop", "supermarket", "convenience", "grocery", "greengrocer")]),
        new("barber",     "Barber",     "حلاق",        true, 0, [T("shop", "hairdresser", "barber")]),
        new("laundry",    "Laundry",    "مغسلة ملابس", true, 0, [T("shop", "laundry", "dry_cleaning")]),

        // ---- Anchors (demand), with weights ----
        new("mall",       "Mall",       "مول",         false, 5, [T("shop", "mall", "department_store"), T("building", "mall")]),
        new("hospital",   "Hospital",   "مستشفى",      false, 4, [T("amenity", "hospital"), T("healthcare", "hospital"), T("building", "hospital")]),
        new("university", "University", "جامعة",       false, 4, [T("amenity", "university", "college"), T("building", "university")]),
        new("school",     "School",     "مدرسة",       false, 2, [T("amenity", "school", "kindergarten"), T("building", "school")]),
        new("clinic",     "Clinic",     "عيادة",       false, 1, [T("amenity", "clinic", "doctors", "dentist"), T("healthcare", "clinic", "doctor", "dentist")]),
        new("mosque",     "Mosque",     "مسجد",        false, 1, [T("amenity", "place_of_worship"), T("building", "mosque")]),
        new("office",     "Office",     "مكاتب",       false, 1, [T("office", "*"), T("building", "office", "commercial")]),
    ];

    public static IEnumerable<Category> Businesses => All.Where(c => c.IsBusiness);
    public static IEnumerable<Category> Anchors => All.Where(c => !c.IsBusiness);

    public static bool IsBusiness(string key) => Businesses.Any(c => c.Key == key);

    public static double AnchorWeight(string key) =>
        All.FirstOrDefault(c => c.Key == key && !c.IsBusiness)?.AnchorWeight ?? 0;

    /// <summary>Returns the first matching category key for a set of OSM tags, or null.
    /// Business types are checked before anchors, so a pharmacy inside a mall stays a pharmacy.</summary>
    public static string? Classify(IReadOnlyDictionary<string, string?> tags)
    {
        foreach (var c in All)
        {
            foreach (var (tag, values) in c.Matches)
            {
                if (!tags.TryGetValue(tag, out var v) || string.IsNullOrWhiteSpace(v)) continue;
                if (values.Contains("*") || values.Contains(v.Trim(), StringComparer.OrdinalIgnoreCase))
                    return c.Key;
            }
        }
        return null;
    }
}
