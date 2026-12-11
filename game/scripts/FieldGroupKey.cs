using System;

namespace Ms2Godot;

/// <summary>
/// The key FieldBuilder.Group puts a drawn copy's group under: its batch key (the model and its alpha shell form), then a
/// suffix per way its copies draw apart. Copies some field lights do not reach draw with their light mask; copies that
/// receive no sun shadow draw with it off; the copies of a lamp the path tracer carries as a traced light leave their lit
/// parts' emission off the paths' bounces, while the copies its cap left out keep it; static copies of a model that animates a
/// material hold their add time. Names no Godot type.
/// </summary>
public static class FieldGroupKey
{
    /// <summary>The suffix of copies that receive no sun shadow (after the batch key; '\n' never ends one).</summary>
    public const string NotReceiving = "\nnorecv";
    /// <summary>The suffix of copies some field lights do not reach, followed by their light bits.</summary>
    public const string LightOff = "\nlightoff";
    /// <summary>The suffix of a traced lamp's copies; before <see cref="Frozen"/>, which ends the key.</summary>
    public const string Traced = "\ntraced";
    /// <summary>The suffix of static entities whose model animates a material: their meshes hold the add time.</summary>
    public const string Frozen = "\nstatic";

    public static string Of(string batch, bool notReceiving, uint lightOff, bool traced, bool frozen) =>
        batch + (notReceiving ? NotReceiving : "") + (lightOff != 0 ? LightOff + lightOff : "") + (traced ? Traced : "")
        + (frozen ? Frozen : "");

    public static bool IsNotReceiving(string key) => key.Contains(NotReceiving, StringComparison.Ordinal);
    public static bool IsTraced(string key) => key.Contains(Traced, StringComparison.Ordinal);
    public static bool IsFrozen(string key) => key.EndsWith(Frozen, StringComparison.Ordinal);
}
