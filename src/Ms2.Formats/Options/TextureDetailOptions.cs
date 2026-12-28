using System;

namespace Ms2.Formats.Options;

/// <summary>
/// The texture detail option ([render] texture_detail; ours, the client has none): Reduced draws the pictures of maps, items,
/// characters and monsters at half their width and height, for graphics chips and phones with little memory. It applies from
/// the next map on. Faces keep their full size, and so does everything that does not come from the model archives' files: the
/// interface, icons, letters, and the pictures players made themselves.
/// </summary>
public static class TextureDetailOptions
{
    public const string Key = "texture_detail";
    public const int Full = 0, Reduced = 1;

    /// <summary>The choices in the list's order.</summary>
    public static readonly int[] Values = { Full, Reduced };
    public static readonly string[] Labels = { "Full", "Reduced" };

    /// <summary>The archive of the effects' pictures. They stay full: the areas that warn of a hit are among them.</summary>
    const string EffectArchive = "Resource/Model/Effect";

    /// <summary>The value a setting's text names; an unknown text gives Full with <paramref name="known"/> false.</summary>
    public static int Parse(string text, out bool known)
    {
        known = true;
        switch (text?.Trim().ToLowerInvariant())
        {
            case null or "" or "full": return Full;
            case "reduced": return Reduced;
        }
        known = false;
        return Full;
    }

    public static string ConfigName(int value) => value == Reduced ? "reduced" : "full";

    /// <summary>What a monster's face pictures are named after: the action the face goes with ("..._idle01.dds", "..._damage.dds"),
    /// with the data's own misspellings. Such a picture often holds the body too; the emotion library changes it whole.</summary>
    static readonly string[] FaceActions =
    {
        "idle", "skill", "skil", "dead", "damage", "damege", "demage", "damg", "attack", "bore", "talk", "tired", "happy", "blink", "angry", "sad", "smile", "sleep",
    };

    /// <summary>Whether Reduced halves this picture of a model archive: not an effect's, and not a face (the folders of the
    /// face items, the npcs' face pictures with the word in their name, and the monsters', <see cref="FaceActions"/>).</summary>
    public static bool Halves(string archive, string entry) =>
        !archive.Equals(EffectArchive, StringComparison.OrdinalIgnoreCase) && !entry.Contains("face", StringComparison.OrdinalIgnoreCase)
        && !(entry.StartsWith("npc_", StringComparison.OrdinalIgnoreCase) && NamesAnAction(entry));

    /// <summary>The name's last part, without its number, is one of <see cref="FaceActions"/>, or a numbered expression ("e01m02").</summary>
    static bool NamesAnAction(ReadOnlySpan<char> entry)
    {
        int dot = entry.LastIndexOf('.');
        if (dot >= 0) entry = entry[..dot];
        var part = entry[(entry.LastIndexOf('_') + 1)..].Trim();
        if (part.Length >= 4 && part[0] is 'e' or 'E' && char.IsAsciiDigit(part[1]) && part.IndexOfAny('m', 'M') > 1) return true;
        part = part.TrimEnd("0123456789");
        foreach (var a in FaceActions) if (part.Equals(a, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
}
