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

    /// <summary>Whether Reduced halves this picture of a model archive: not an effect's, and not a face (the folders of the
    /// face items, and the npcs' own face pictures, which have the word in their name).</summary>
    public static bool Halves(string archive, string entry) =>
        !archive.Equals(EffectArchive, StringComparison.OrdinalIgnoreCase) && !entry.Contains("face", StringComparison.OrdinalIgnoreCase);
}
