using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>What stands in a child of a number's animation.</summary>
internal enum DamageSlot { Empty, Number, Copy, Word, Effect, Coins, Light }

/// <summary>One of the animations a number moves in, from its timeline.</summary>
internal sealed class DamageAniPicture
{
    public string Class;
    public NativeSweep Sweep;
    /// <summary>What each part of <see cref="Sweep"/> holds, and whether the part is drawn through the brightening colour matrix.</summary>
    public DamageSlot[] Slots;
    public bool[] Boost;
    /// <summary>The frame of the label "_next", -1 without it.</summary>
    public int Next;
    /// <summary>The coins flying off a meso gain: a clip of its own inside the animation.</summary>
    public NativeSweep Coins;
}

/// <summary>A picture out of one of the damage movies, with the box the layout goes by.</summary>
internal readonly record struct DamageGlyph(string Movie, string Class, NativePicture Picture, Rect2 Bounds);

/// <summary>The pictures of one damage movie.</summary>
internal abstract class DamagePictureArt : HeadSignArt
{
    readonly string movie;

    protected DamagePictureArt(UiAssets assets, string movie, string signs, Action<NativePictures> ask, System.Threading.Tasks.Task<NativeWindowArt> started)
        : base(assets, movie, signs, ask, started) => this.movie = movie;

    protected static void Take(NativePictures pics, string cls) { if (pics.Has(cls)) pics.Get(cls); }

    /// <summary>What keeps a class from being drawn as one still picture on the shared page, null when nothing does.</summary>
    protected static string Fault(NativePictures pics, string cls)
    {
        if (!pics.Has(cls)) return null;
        var picture = pics.Get(cls);
        return picture.HasAdd || picture.HasTint ? cls + " is drawn with more than its pixels" : pics.Timeline(cls).Frames > 1 ? cls + " moves" : null;
    }

    internal bool Find(string cls, out DamageGlyph glyph)
    {
        var pics = Art.Pictures;
        glyph = default;
        if (cls == null || !pics.Has(cls)) return false;
        // the global words place an image by its name only, which gives the class no box of its own
        var picture = MadeOf(cls) ?? pics.Get(cls);
        glyph = new DamageGlyph(movie, cls, picture, pics.BoundsOf(cls) is { } box && box.HasArea() ? box : picture.Bounds);
        return true;
    }

    /// <summary>The picture of a class a worker made after the others, null for one it did not or that is not there yet.</summary>
    protected virtual NativePicture MadeOf(string cls) => null;

    internal void Used() => Painted();
}

/// <summary>The damage numbers: the animations, the digits and the words of the uidamagetext movie.</summary>
internal sealed class DamageSignArt : DamagePictureArt
{
    public const string Movie = "uidamagetext";
    const string CoinsOf = "/mesoeff", ItemHost = "dmg_mc_item", ItemIcon = "icon";
    static readonly ConditionalWeakTable<UiAssets, DamageSignArt> all = new();

    static readonly DamageAni[] anis =
    [
        DamageAni.NpcCritical, DamageAni.NpcNormal, DamageAni.PcCritical, DamageAni.PcNormal, DamageAni.Recover, DamageAni.RecoverCritical,
        DamageAni.Miss, DamageAni.BlockMonster, DamageAni.BlockPc, DamageAni.Exp, DamageAni.Meso, DamageAni.ItemDown,
    ];
    static readonly string[] sets = ["Monster", "MonsterCri", "PCMonster", "PCMonsterCri", "User", "UserCri", "Recover", "RecoverCri", "Exp", "Meso"];
    static readonly string[] signs = ["0", "1", "2", "3", "4", "5", "6", "7", "8", "9", "Plus", "Minus", "Exp", "Meso"];
    static readonly string[] effects = ["dmg_mc_miss_monster", "dmg_mc_miss_pc", "dmg_mc_block_monster", "dmg_mc_block_pc"];

    readonly Dictionary<string, DamageAniPicture> pictures = new();

    DamageSignArt(UiAssets assets) : base(assets, Movie, "damage numbers", Ask, NativeWindowArt.StartPart(assets, Movie, DamageSignArt.Ask)) { }

    public static DamageSignArt Of(UiAssets assets) => all.GetValue(assets, static a => new DamageSignArt(a));

    static IEnumerable<string> Classes()
    {
        foreach (string set in sets) foreach (string sign in signs) yield return set + sign;
        foreach (string effect in effects) yield return effect;
    }

    public static void Ask(NativePictures pics)
    {
        foreach (var ani in anis)
        {
            pics.Tracks(ani.Class);
            if (ani.HasMesoEffect) pics.Tracks(ani.Class + CoinsOf);
        }
        foreach (string cls in Classes()) Take(pics, cls);
    }

    internal double Fps => Art.Pictures.Rate;
    /// <summary>Where an item's picture stands beside its number, and the box it fills.</summary>
    internal (Transform2D Place, Rect2 Box)? Item { get; private set; }

    /// <summary>An animation, its still pictures with their pages. Null for a class that is none.</summary>
    internal DamageAniPicture Ani(string cls)
    {
        if (!pictures.TryGetValue(cls, out var picture)) return null;
        Art.Pictures.Tracks(cls);
        if (picture.Coins != null) Art.Pictures.Tracks(cls + CoinsOf);
        return picture;
    }

    protected override string LayOut(NativePictures pics)
    {
        foreach (var ani in anis)
        {
            if (!pics.Has(ani.Class)) return ani.Class;
            var picture = new DamageAniPicture { Class = ani.Class, Sweep = pics.Tracks(ani.Class), Next = pics.Timeline(ani.Class).Labels.TryGetValue("_next", out int next) ? next : -1 };
            var parts = picture.Sweep.Parts;
            picture.Slots = new DamageSlot[parts.Count];
            picture.Boost = new bool[parts.Count];
            for (int i = 0; i < parts.Count; i++)
            {
                picture.Slots[i] = parts[i].Name switch
                {
                    "dummy" => DamageSlot.Number,
                    "dummy1" => DamageSlot.Copy,
                    "cridmy" or "cridmy1" => DamageSlot.Word,
                    "exeff" => DamageSlot.Effect,
                    "mesoeff" => DamageSlot.Coins,
                    _ => parts[i].Pictures != null ? DamageSlot.Light : DamageSlot.Empty,
                };
                if (picture.Slots[i] == DamageSlot.Light && parts[i].Lights != null) return "a light that changes in " + ani.Class;
                if (pics.ColorMatrixOf(ani.Class, parts[i]) is not { } matrix) continue;
                if (!Brightens(matrix)) return "the colour matrix of " + ani.Class;
                picture.Boost[i] = true;
            }
            if (Array.IndexOf(picture.Slots, DamageSlot.Number) < 0) return "the number of " + ani.Class;
            if (Array.IndexOf(picture.Slots, DamageSlot.Coins) >= 0) picture.Coins = pics.Tracks(ani.Class + CoinsOf);
            pictures[ani.Class] = picture;
        }
        foreach (string cls in Classes()) if (Fault(pics, cls) is { } fault) return fault;
        Item = pics.TransformOf(ItemHost, ItemIcon) is { } place && pics.BoundsOf(ItemHost, ItemIcon) is { } box ? (place, place.AffineInverse() * box) : null;
        return null;
    }

    // the shader of the numbers knows this matrix only: 1.25 times the colour, 15.875 of 255 less
    static bool Brightens(float[] m)
    {
        for (int i = 0; i < 20; i++)
        {
            float want = i % 5 == 4 ? i < 15 ? -15.875f : 0 : i % 6 != 0 ? 0 : i < 15 ? 1.25f : 1;
            if (MathF.Abs(m[i] - want) > 1e-3f) return false;
        }
        return true;
    }
}

/// <summary>The words of the damage numbers: Miss, Block, Critical and Exp, also in the look of each damage font. The commondamagefont movie.</summary>
internal sealed class DamageWordArt : DamagePictureArt
{
    public const string Movie = "commondamagefont";
    static readonly ConditionalWeakTable<UiAssets, DamageWordArt> all = new();
    static readonly string[] words =
    [
        "RecoverExp", "ExpExp", "UserMiss", "UserBlock", "PCMonsterMiss", "PCMonsterBlock", "MonsterMiss", "MonsterBlock",
        "dmg_mc_recovercri", "dmg_mc_pcmonstercri", "dmg_mc_pccri", "dmg_mc_monstercri",
    ];

    DamageWordArt(UiAssets assets) : base(assets, Movie, "words of the damage numbers", Ask, NativeWindowArt.StartPart(assets, Movie, DamageWordArt.Ask)) { }

    public static DamageWordArt Of(UiAssets assets) => all.GetValue(assets, static a => new DamageWordArt(a));

    public static void Ask(NativePictures pics) { foreach (string word in words) Take(pics, word); }

    // what DamageLook names in the look of a font
    static readonly string[] fontWords = ["Miss_", "Block_", "dmg_mc_monstercri_"];
    readonly Dictionary<string, (string Font, int At)> worn = new();

    /// <summary>Has a worker make the words in the look of a damage font and read their atlases. A number painted before they are
    /// there makes its own.</summary>
    internal void Worn(string font)
    {
        int at = 0;
        foreach (string word in fontWords)
            if (Art.Pictures.Has(word + font)) worn[word + font] = (font, at++);
        if (at > 0) WordsRead(font);
    }

    /// <summary>The words of a worn font are there: no frame makes them.</summary>
    internal bool WordsRead(string font) => Words(font, out _);

    bool Words(string font, out NativePicture[] made) => Art.Pictures.Later("the words of font " + font, Transform2D.Identity, 0, pics =>
    {
        var all = new List<NativePicture>();
        foreach (string word in fontWords) if (pics.Has(word + font)) all.Add(pics.Get(word + font));
        return [.. all];
    }, out made);

    protected override NativePicture MadeOf(string cls) =>
        worn.TryGetValue(cls, out var word) && Words(word.Font, out var made) && word.At < made.Length ? made[word.At] : null;

    protected override string LayOut(NativePictures pics)
    {
        foreach (string word in words) if (Fault(pics, word) is { } fault) return fault;
        return null;
    }
}

/// <summary>The digits of one damage font, a movie of its own.</summary>
internal sealed class DamageFontArt : DamagePictureArt
{
    const string Prefix = "uidamagefont_";
    static readonly ConditionalWeakTable<UiAssets, ConcurrentDictionary<string, DamageFontArt>> all = new();

    DamageFontArt(UiAssets assets, string movie) : base(assets, movie, "damage font", Ask, NativeWindowArt.StartPart(assets, movie, DamageFontArt.Ask)) { }

    /// <summary>The font of a name (the number in its movie's name). Its movie is read by a worker.</summary>
    public static DamageFontArt Of(UiAssets assets, string name) =>
        all.GetOrCreateValue(assets).GetOrAdd(name, static (n, a) => new DamageFontArt(a, Prefix + n), assets);

    static IEnumerable<string> Classes(NativePictures pics)
    {
        string id = pics.Movie[(pics.Movie.LastIndexOf('_') + 1)..];
        for (int i = 0; i < 10; i++) { yield return "Nor" + i + "_" + id; yield return "Cri" + i + "_" + id; }
    }

    public static void Ask(NativePictures pics) { foreach (string cls in Classes(pics)) Take(pics, cls); }

    protected override string LayOut(NativePictures pics)
    {
        foreach (string cls in Classes(pics)) if (Fault(pics, cls) is { } fault) return fault;
        return null;
    }
}
