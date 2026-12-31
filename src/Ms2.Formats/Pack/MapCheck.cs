using System.Globalization;
using System.Xml;

namespace Ms2.Formats.Pack;

/// <summary>
/// The numbers of a map (<c>.xblock</c>) or of a kind of object (<c>.flat</c>) in a server's pack. The client makes a node of every object
/// and lays grids over all that a map holds (floors, lamps, collision), so one object far outside or without an end would take the time and the
/// memory of a map of that size. The largest of the game's own maps: 48,920 objects with 159,748 settings, 50,625 from the origin, 150,000
/// wide, a scale of 55.
/// </summary>
sealed class MapCheck
{
    internal const int MaxObjects = 100_000, MaxSettings = 500_000;
    internal const double MaxFar = 1_000_000, MaxScale = 1000;

    // what the client places or sizes something by
    static readonly HashSet<string> places = new(StringComparer.Ordinal)
    {
        "Position", "Rotation", "ShapeDimensions", "GeneratePhysXDimension", "PortalDimension", "PortalOffset", "OffsetPosition", "RegionDimension",
        "moveDirection", "Gravity", "Range", "Scope", "SoundRadius", "VRadius",
    };

    int objects, settings;
    string property;

    /// <summary>A check for the file, null for one that is no part of a map.</summary>
    internal static MapCheck For(string name) =>
        name.EndsWith(".xblock", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".flat", StringComparison.OrdinalIgnoreCase) ? new() : null;

    /// <summary>What is wrong with the element the reader stands on, or null.</summary>
    internal string Fault(XmlReader x)
    {
        switch (x.Name)
        {
            case "entity": return ++objects > MaxObjects ? $"it has more than {MaxObjects} objects" : null;
            case "property": property = x.GetAttribute("name"); return null;
            case "set" when property != null:
                if (++settings > MaxSettings) return $"its objects have more than {MaxSettings} settings";
                return x.GetAttribute("value") is { } value && !Fits(value) ? $"a {property} of {(value.Length > 60 ? value[..60] : value)}" : null;
            default: return null;
        }
    }

    bool Fits(string value)
    {
        if (property == "Scale") return Within(value, MaxScale);
        if (places.Contains(property)) return Within(value, MaxFar);
        if (property != "AttachedObjects") return true;
        string[] p = value.Split(';');              // point; model; position; rotation; scale (FieldEntity.AttachedObjects)
        return (p.Length < 3 || Within(p[2], MaxFar)) && (p.Length < 4 || Within(p[3], MaxFar)) && (p.Length < 5 || Within(p[4], MaxScale));
    }

    // what is no number is 0 to the client
    static bool Within(string value, double most)
    {
        foreach (var part in value.Split(','))
            if (double.TryParse(part.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double d) && !(Math.Abs(d) <= most)) return false;
        return true;
    }
}
