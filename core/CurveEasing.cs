namespace Super.Launcher;

// Super's easings by name, with the sums of its Ease.Apply (Easing.cs), so a preset draws as the game plays it.
// A name is a family and a side: "BackInOut" is Back played in and out; the cubic ones have no family ("In").
public static class CurveEasing
{
    public const string Linear = "Linear";
    public const string Spring = "Spring";
    public const string Wobble = "Wobble";

    private const double Back = 1.70158;
    private static readonly string[] Families = ["Sine", "Quad", "Quart", "Quint", "Expo", "Circ", "Back", "Elastic", "Bounce"];
    private static readonly string[] Sides = ["In", "Out", "InOut"];
    private static readonly string[] SidesLongestFirst = ["InOut", "In", "Out"];

    // Every preset: Linear, the cubic In/Out/InOut, the Penner families, then Spring and Wobble.
    public static readonly IReadOnlyList<string> Presets =
        [Linear, .. Sides, .. Families.SelectMany(family => Sides.Select(side => family + side)), Spring, Wobble];

    // The preset as Super spells it, for a name in any case, or null when there's none.
    public static string? Find(string? name) => Presets.FirstOrDefault(known => known.Equals(name, StringComparison.OrdinalIgnoreCase));

    // The name easings.net gives a preset, or null for those it doesn't have.
    public static string? EasingsNetName(string preset) =>
        Split(preset) is (var family, var side) && (family == "" || Families.Contains(family))
            ? $"ease{side}{(family == "" ? "Cubic" : family)}"
            : null;

    // Super's Ease.Apply. Wobble isn't an easing: CurveShape plays it.
    public static double Ease(string preset, double t)
    {
        switch (preset)
        {
            case Linear:
                return t;
            case Spring:
                return t >= 1 ? 1 : 1 - Math.Exp(-6 * t) * (Math.Cos(9 * t) + 6.0 / 9.0 * Math.Sin(9 * t));
            case "BackInOut":
            {
                const double c = Back * 1.525;
                if (t < 0.5)
                {
                    double u = 2 * t;
                    return u * u * ((c + 1) * u - c) / 2;
                }

                double v = 2 * t - 2;
                return (v * v * ((c + 1) * v + c) + 2) / 2;
            }
            case "ElasticInOut":
            {
                if (t <= 0 || t >= 1)
                {
                    return t;
                }

                double wave = Math.Sin((20 * t - 11.125) * (2 * Math.PI / 4.5));
                return t < 0.5 ? -(Math.Pow(2, 20 * t - 10) * wave) / 2 : Math.Pow(2, -20 * t + 10) * wave / 2 + 1;
            }
            case "BounceIn":
                return 1 - Bounce(1 - t);
            case "BounceOut":
                return Bounce(t);
            case "BounceInOut":
                return t < 0.5 ? (1 - Bounce(1 - 2 * t)) / 2 : (1 + Bounce(2 * t - 1)) / 2;
        }

        var (family, side) = Split(preset) ?? throw new ArgumentOutOfRangeException(nameof(preset), preset, "There is no such easing.");
        return side switch
        {
            "In" => In(family, t),
            "Out" => 1 - In(family, 1 - t),
            _ => t < 0.5 ? In(family, 2 * t) / 2 : 1 - In(family, 2 - 2 * t) / 2,
        };
    }

    // "BackInOut" as ("Back", "InOut"), or null for a name with no side.
    private static (string Family, string Side)? Split(string preset) =>
        SidesLongestFirst.FirstOrDefault(side => preset.EndsWith(side, StringComparison.Ordinal)) is { } side
            ? (preset[..^side.Length], side)
            : null;

    private static double In(string family, double t) => family switch
    {
        "" => t * t * t,
        "Quad" => t * t,
        "Quart" => t * t * t * t,
        "Quint" => t * t * t * t * t,
        "Sine" => 1 - Math.Cos(t * Math.PI / 2),
        "Expo" => t <= 0 ? 0 : Math.Pow(2, 10 * t - 10),
        "Circ" => 1 - Math.Sqrt(1 - t * t),
        "Back" => (Back + 1) * t * t * t - Back * t * t,
        "Elastic" => t <= 0 ? 0 : t >= 1 ? 1 : -Math.Pow(2, 10 * t - 10) * Math.Sin((10 * t - 10.75) * (2 * Math.PI / 3)),
        _ => throw new ArgumentOutOfRangeException(nameof(family), family, "There is no such easing."),
    };

    private static double Bounce(double t)
    {
        const double strength = 7.5625;
        const double width = 2.75;
        if (t < 1 / width)
        {
            return strength * t * t;
        }

        if (t < 2 / width)
        {
            t -= 1.5 / width;
            return strength * t * t + 0.75;
        }

        if (t < 2.5 / width)
        {
            t -= 2.25 / width;
            return strength * t * t + 0.9375;
        }

        t -= 2.625 / width;
        return strength * t * t + 0.984375;
    }
}
