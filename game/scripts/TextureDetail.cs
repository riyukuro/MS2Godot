using System;
using System.Threading;
using Godot;
using Ms2.Formats.Options;
using Ms2.Formats.Pixels;

namespace Ms2Godot;

/// <summary>
/// The texture detail in force (<see cref="TextureDetailOptions"/>, <see cref="Settings.TextureDetail"/>): taken over when a
/// field starts to load, so a change shows from the next map on and one map never mixes the two. The lobby (character select
/// and creation) always has the full pictures. Every picture of a model goes through <see cref="ModelBuilder"/>'s one decode,
/// which goes by the detail in force when the builder was made, so a worker that ends after a map change still fits its key.
/// The interface, icons and players' own pictures have loaders of their own and are never halved.
/// </summary>
public static class TextureDetail
{
    /// <summary>What the texture cache's key of a halved picture ends with.</summary>
    public const string KeyEnd = "|half";

    static volatile bool reduced;

    /// <summary>The current field has the reduced pictures.</summary>
    public static bool Reduced => reduced;

    /// <summary>The pictures halved in this run and the bytes that saved, in memory (the log, checks).</summary>
    public static int Halved;
    public static long SavedBytes;

    /// <summary>A field starts to load (main thread): the setting is taken over. The interface's character views keep pictures by
    /// name, so they start anew when it changed.</summary>
    public static void FieldBegins(bool lobby)
    {
        bool want = !lobby && Settings.TextureDetail == TextureDetailOptions.Reduced;
        if (want == reduced) return;
        reduced = want;
        ModelBuilder.DropUi();
        GD.Print("textures: " + (want ? "reduced" : "full") + " from this map on");
    }

    /// <summary>The DDS file without its largest level (<see cref="DdsTopLevel.Drop"/>), counted.</summary>
    internal static Span<byte> Halve(Span<byte> file)
    {
        var small = DdsTopLevel.Drop(file);
        if (small.Length == file.Length) return file;
        Count(file.Length - small.Length);
        return small;
    }

    /// <summary>Counts a picture that came without its largest level of <paramref name="bytes"/>.</summary>
    internal static void Count(int bytes)
    {
        Interlocked.Increment(ref Halved);
        Interlocked.Add(ref SavedBytes, bytes);
    }
}
