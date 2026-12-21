using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Super.Launcher;

public enum CurveTangentKind
{
    Auto,
    Linear,
    Constant,
    Custom,
}

public readonly record struct CurveKeyPoint(double Time, double Value, CurveTangentKind Tangent = CurveTangentKind.Auto, double In = 0, double Out = 0);

// A curve as a game's JSON holds it, drawn and written by the Curves tab. One of:
//   "backOut"                                        a preset: one of Super's Easing names
//   { "easing": "quadOut", "return": true }          a preset played up to halfway and mirrored back down
//   { "easing": "wobble", "swings": 3, "decay": 4 }  swings around 0 that die away
//   [[0, 0], [0.5, 1, 0, 0], [1, 0]]                 keys: [time, value] joined by lines, or with in and out slopes
//   { "keys": [ { "time": 0, "value": 0, ... } ] }   keys as objects, with Super's tangent/in/out or Unity's inTangent/outTangent
// The sums are Super's (Easing.cs, Curve.cs), so the graph is what the game plays.
public sealed class CurveShape
{
    public const double DefaultSwings = 3;
    public const double DefaultDecay = 4;

    private double[] _in = [];
    private double[] _out = [];

    private CurveShape()
    {
    }

    // The preset's name as Super spells it ("BackOut"), or null for keys.
    public string? Preset { get; private init; }

    // The preset played to its end by halfway, then mirrored back to its start.
    public bool Return { get; private init; }

    public double Swings { get; private init; } = DefaultSwings;

    public double Decay { get; private init; } = DefaultDecay;

    public IReadOnlyList<CurveKeyPoint> Keys { get; private init; } = [];

    // The preset was written with a capital ("BackOut" rather than "backOut").
    public bool Capitalized { get; private init; }

    public bool IsWobble => Preset == CurveEasing.Wobble;

    public double Start => Preset is null ? Keys[0].Time : 0;

    public double End => Preset is null ? Keys[^1].Time : 1;

    public string Summary => Preset is null
        ? Keys.Count == 1 ? "1 key" : $"{Keys.Count} keys"
        : IsWobble ? $"Wobble, {Number(Swings)} swings, decay {Number(Decay)}"
        : Return ? Preset + ", there and back"
        : Preset;

    public static CurveShape Of(string preset, bool @return = false, double swings = DefaultSwings, double decay = DefaultDecay) =>
        Named(preset, @return, swings, decay) ?? throw new ArgumentException($"There is no preset \"{preset}\".");

    public static CurveShape? OfKeys(IReadOnlyList<CurveKeyPoint> keys)
    {
        bool finite = keys.All(key => double.IsFinite(key.Time) && double.IsFinite(key.Value) && double.IsFinite(key.In) && double.IsFinite(key.Out));
        bool rising = keys.Zip(keys.Skip(1)).All(pair => pair.First.Time < pair.Second.Time);
        if (keys.Count == 0 || !finite || !rising)
        {
            return null;
        }

        var shape = new CurveShape { Keys = [.. keys] };
        shape.FindSlopes();
        return shape;
    }

    // The curve a JSON value holds, or null when it isn't one.
    public static CurveShape? Parse(JsonNode? node) => node switch
    {
        JsonValue value when value.TryGetValue(out string? name) => Named(name, false, DefaultSwings, DefaultDecay),
        JsonArray keys => FromKeys(keys, ArrayKey),
        JsonObject curve when Text(curve, "easing") is { } easing => Named(easing,
            curve["return"] is JsonValue back && back.TryGetValue(out bool on) && on,
            Double(curve, "swings") ?? DefaultSwings, Double(curve, "decay") ?? DefaultDecay),
        JsonObject curve when curve["keys"] is JsonArray keys => FromKeys(keys, ObjectKey),
        _ => null,
    };

    public static CurveShape? Parse(string json)
    {
        try
        {
            return Parse(JsonNode.Parse(json, documentOptions: LenientJson.Options));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public double Evaluate(double time)
    {
        if (Preset is null)
        {
            return KeysAt(time);
        }

        double t = Math.Clamp(time, 0, 1);
        if (IsWobble)
        {
            return t >= 1 ? 0 : Math.Exp(-Decay * t) * Math.Sin(2 * Math.PI * Swings * t);
        }

        return CurveEasing.Ease(Preset, Return ? (t < 0.5 ? 2 * t : 2 - 2 * t) : t);
    }

    // The value as one line of JSON. A preset alone is its name; one with options is an object. Keys are arrays.
    public string ToJson(bool capitalized)
    {
        if (Preset is null)
        {
            return "[" + string.Join(", ", Keys.Select((key, i) => key.Tangent == CurveTangentKind.Linear
                ? $"[{Number(key.Time)}, {Number(key.Value)}]"
                : $"[{Number(key.Time)}, {Number(key.Value)}, {Number(_in[i])}, {Number(_out[i])}]")) + "]";
        }

        string name = "\"" + (capitalized ? Preset : char.ToLowerInvariant(Preset[0]) + Preset[1..]) + "\"";
        return IsWobble ? $"{{ \"easing\": {name}, \"swings\": {Number(Swings)}, \"decay\": {Number(Decay)} }}"
            : Return ? $"{{ \"easing\": {name}, \"return\": true }}"
            : name;
    }

    private static CurveShape? Named(string? name, bool @return, double swings, double decay) =>
        CurveEasing.Find(name) is not { } preset || !double.IsFinite(swings) || !double.IsFinite(decay)
            ? null
            : new CurveShape { Preset = preset, Return = @return && preset != CurveEasing.Wobble, Swings = swings, Decay = decay, Capitalized = char.IsUpper(name![0]) };

    // Keys in one form throughout: every item must be one, or it's no curve.
    private static CurveShape? FromKeys(JsonArray keys, Func<JsonNode?, CurveKeyPoint?> read)
    {
        var points = keys.Select(read).ToList();
        return points.All(point => point is not null) ? OfKeys([.. points.Select(point => point!.Value)]) : null;
    }

    // [time, value] for lines, [time, value, in, out] with slopes.
    private static CurveKeyPoint? ArrayKey(JsonNode? node)
    {
        double[] n = node is JsonArray { Count: 2 or 4 } values ? [.. values.Select(value => Double(value) ?? double.NaN)] : [];
        return n.Length == 0 || n.Any(double.IsNaN) ? null
            : n.Length == 2 ? new CurveKeyPoint(n[0], n[1], CurveTangentKind.Linear)
            : new CurveKeyPoint(n[0], n[1], CurveTangentKind.Custom, n[2], n[3]);
    }

    private static CurveKeyPoint? ObjectKey(JsonNode? node)
    {
        if (node is not JsonObject key || Double(key, "time") is not { } time || Double(key, "value") is not { } value)
        {
            return null;
        }

        // Unity's keys always carry their slopes.
        if (Double(key, "inTangent") is { } unityIn && Double(key, "outTangent") is { } unityOut)
        {
            return new CurveKeyPoint(time, value, CurveTangentKind.Custom, unityIn, unityOut);
        }

        var tangent = CurveTangentKind.Auto;
        if (Text(key, "tangent") is { } named && !Enum.TryParse(named, ignoreCase: true, out tangent))
        {
            return null;
        }

        return tangent == CurveTangentKind.Custom
            ? new CurveKeyPoint(time, value, tangent, Double(key, "in") ?? 0, Double(key, "out") ?? 0)
            : new CurveKeyPoint(time, value, tangent);
    }

    private static string? Text(JsonObject parent, string key) =>
        Find(parent, key) is JsonValue value && value.TryGetValue(out string? text) ? text : null;

    private static double? Double(JsonObject parent, string key) => Double(Find(parent, key));

    private static double? Double(JsonNode? node) =>
        node is JsonValue value && value.GetValueKind() == JsonValueKind.Number && value.TryGetValue(out double number) ? number : null;

    private static JsonNode? Find(JsonObject parent, string key) =>
        parent.FirstOrDefault(property => property.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Value;

    private static string Number(double value) => Math.Round(value, 4).ToString("0.####", CultureInfo.InvariantCulture);

    // Super's Curve.Slopes.
    private void FindSlopes()
    {
        int count = Keys.Count;
        _in = new double[count];
        _out = new double[count];
        for (int i = 0; i < count; i++)
        {
            var key = Keys[i];
            double? before = i > 0 ? Slope(Keys[i - 1], key) : null;
            double? after = i < count - 1 ? Slope(key, Keys[i + 1]) : null;
            double through = before is null || after is null ? 0 : Slope(Keys[i - 1], Keys[i + 1]);
            (_in[i], _out[i]) = key.Tangent switch
            {
                CurveTangentKind.Auto => (through, through),
                CurveTangentKind.Linear => (before ?? after ?? 0, after ?? before ?? 0),
                CurveTangentKind.Custom => (key.In, key.Out),
                _ => (0, 0), // Constant: held, so no slope
            };
        }

        static double Slope(CurveKeyPoint from, CurveKeyPoint to) => (to.Value - from.Value) / (to.Time - from.Time);
    }

    // Super's Curve.Evaluate: cubic Hermite between keys, holding the end values outside them.
    private double KeysAt(double time)
    {
        if (time <= Start || Keys.Count == 1)
        {
            return Keys[0].Value;
        }

        if (time >= End)
        {
            return Keys[^1].Value;
        }

        int segment = 0;
        while (segment < Keys.Count - 2 && Keys[segment + 1].Time <= time)
        {
            segment++;
        }

        var from = Keys[segment];
        var to = Keys[segment + 1];
        if (from.Tangent == CurveTangentKind.Constant)
        {
            return from.Value;
        }

        double length = to.Time - from.Time;
        double s = (time - from.Time) / length;
        double s2 = s * s;
        double s3 = s2 * s;
        return (2 * s3 - 3 * s2 + 1) * from.Value
            + (s3 - 2 * s2 + s) * length * _out[segment]
            + (-2 * s3 + 3 * s2) * to.Value
            + (s3 - s2) * length * _in[segment + 1];
    }
}
