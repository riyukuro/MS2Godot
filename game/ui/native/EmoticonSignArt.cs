using System;
using System.Runtime.CompilerServices;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>What the emoticons over the heads (<see cref="EmoticonSign"/>) are drawn from: a picture for each name, whose clips play by
/// themselves, and the clip they rise and sink in.</summary>
public sealed class EmoticonSignArt : HeadSignArt
{
    public const string Movie = "uiemoticon";
    const string Kind = "emoticon_movie_", Npc = Kind + "npc_", Quest = Kind + "quest_", Clip = "emoticon_movie_icon", Holder = "dynamicContainer", Ground = "bg";
    /// <summary>How far an emoticon stands over its point.</summary>
    const float Over = 15;

    static readonly ConditionalWeakTable<UiAssets, EmoticonSignArt> all = new();

    NativeSweep.Part swing;

    EmoticonSignArt(UiAssets assets) : base(assets, Movie, "emoticons", Ask, NativeWindowArt.StartPart(assets, Movie, EmoticonSignArt.Ask)) { }

    /// <summary>The art of these UI packs, begun on a worker with the first call.</summary>
    public static EmoticonSignArt Of(UiAssets assets) => all.GetValue(assets, static a => new EmoticonSignArt(a));

    /// <summary>How they rise and sink. An emoticon itself plays for seconds and takes a while to make: it comes with the first one that has it.</summary>
    public static void Ask(NativePictures pics) => pics.Tracks(Clip);

    /// <summary>The picture of an emoticon.</summary>
    internal static NativePicture Of(NativePictures pics, string name) => pics.Playing(name, Transform2D.Identity);

    internal double Fps { get; private set; }
    /// <summary>For the checks.</summary>
    internal NativePictures Pictures => Art.Pictures;
    /// <summary>The frames in which an emoticon rises and sinks once.</summary>
    internal int Swing => swing.Frames.Length;

    protected override string LayOut(NativePictures pics)
    {
        var clip = pics.Tracks(Clip);
        Fps = pics.Rate;
        swing = clip.Parts.Find(static p => p.Name == Holder);
        return swing == null || clip.Frames < 2 ? "how the emoticons rise and sink" : null;
    }

    /// <summary>The marks of the quests and the npcs' emoticons the movie has.</summary>
    internal static System.Collections.Generic.IEnumerable<string> Names(NativeArt layouts)
    {
        foreach (string kind in new[] { Quest, Npc }) foreach (string name in layouts.ClassesOf(Movie, kind)) yield return name;
    }

    /// <summary>The picture of an emoticon is there now.</summary>
    internal event Action Came { add => Art.Pictures.Came += value; remove => Art.Pictures.Came -= value; }

    internal LayerTrack Build(LayerTree tree, out DrawLayer holder) => tree.Track(holder = tree.Add(tree.Root), swing);

    /// <summary>Draws the emoticon of the name, whose middle stands over the point; where it stands, or null when nothing is drawn: there is
    /// none of the name, or it <paramref name="waits"/> for <see cref="Came"/>.</summary>
    internal Vector2? Paint(PopupInk ink, string name, out bool waits)
    {
        var pics = Art.Pictures;
        waits = false;
        if (!name.StartsWith(Quest, StringComparison.Ordinal) && !name.StartsWith(Npc, StringComparison.Ordinal)) return null;
        waits = !pics.Later(name, Transform2D.Identity, 0, p => p.Has(name) ? [Of(p, name)] : [], out var made);
        if (made.Length == 0) return null;
        ink.Put(made[0]);
        Art.EndReads();     // not Painted: the atlases of these names would be read ahead for the next ones, who have others
        var ground = pics.BoundsOf(name, Ground)?.Size ?? Vector2.Zero;
        return new Vector2(-ground.X / 2, -Mathf.Floor(ground.Y) - Over);
    }
}
