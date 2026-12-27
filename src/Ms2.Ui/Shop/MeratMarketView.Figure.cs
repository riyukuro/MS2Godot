using Ms2.Avm2;

namespace Ms2.Ui.Shop;

/// <summary>A skin colour the body can take, with the colour of its button.</summary>
public readonly record struct MarketSkin(uint First, uint Second, uint Shown);

/// <summary>An offer the figure wears: a press opens or takes it off.</summary>
/// <param name="Slot">Its place among the figure's icons, which the controller knows it by.</param>
public sealed record MarketWorn(int Slot, string Icon, int Grade, string Oid, bool Opens, IReadOnlyDictionary<string, object> Members, Func<IDictionary<string, object>> Tip);

/// <summary>The preview of the Meret Market: which figure shows, what it wears, and which of the controls beside it are there.</summary>
public sealed class MarketFigure
{
    /// <summary>0 the player's character, 1 the body of the other gender, 2 a cube, 3 a ride, 4 a pet.</summary>
    public int Model { get; internal set; }
    public bool Radio { get; internal set; } = true;
    public string Radio1 { get; private set; } = "";
    public string Radio2 { get; private set; } = "";
    public bool CanWearOwn { get; internal set; } = true;
    public bool CanBare { get; internal set; } = true;
    public bool HasSkins { get; internal set; }
    public bool HasPoses { get; internal set; } = true;
    public bool HasColoring { get; internal set; } = true;
    public bool Coloring { get; internal set; }
    public IReadOnlyList<MarketSkin> Skins { get; private set; } = [];
    public int Skin { get; internal set; }
    public int Pose { get; internal set; }
    /// <summary>How much of the ground behind the figure shows, 0..1.</summary>
    public double Ground { get; internal set; } = 1;
    /// <summary>The picture of a design of a home; "" for none.</summary>
    public string Blueprint { get; internal set; } = "";
    public IReadOnlyList<MarketWorn> Worn => worn;
    internal readonly List<MarketWorn> worn = new();

    // ---- a score or an instrument
    public bool HasMusic { get; internal set; }
    public bool HasAbout { get; internal set; }
    public string Title { get; internal set; } = "";
    public string Writer { get; internal set; } = "";
    public string About { get; internal set; } = "";
    public bool Playing { get; internal set; }
    /// <summary>The notes that dance beside a score that plays.</summary>
    public bool Notes { get; internal set; }
    /// <summary>The place in the piece and its length, in seconds.</summary>
    public int Second { get; internal set; }
    public int Seconds { get; internal set; } = 1;
    public string Time => $"{Second / 60:00}:{Second % 60:00}";

    internal void Start(IReadOnlyList<MarketSkin> skins, string radio1, string radio2)
    {
        (Skins, Radio1, Radio2, Model) = (skins, radio1, radio2, 0);
        // no row of the palette is the player's own skin, which stands last
        Skin = Math.Max(0, skins.Count - 1);
    }

    /// <summary>The controls a figure of the kind has (SetPreviewControls, SetMusicInfo and SetBlueprintInfo fill them).</summary>
    internal void Take(int model, IReadOnlyDictionary<string, object> d)
    {
        bool B(string key) => d.TryGetValue(key, out var v) && !Rt.IsNullish(v) && Rt.ToBoolean(v);
        static string S(IReadOnlyDictionary<string, object> of, string key) => of.TryGetValue(key, out var v) && !Rt.IsNullish(v) ? Rt.ToString(v) ?? "" : "";
        Model = model;
        (Radio, CanWearOwn, CanBare, HasSkins) = (B("showRadio"), B("enableShowMyEquip"), B("enableUnEquipAll"), B("showSkinColorList"));
        (HasPoses, HasColoring, HasMusic) = (B("showActionList"), B("showPreviewColoring"), B("showMusicControl"));
        var music = d.TryGetValue("musicInfo", out var m) ? MeratMarketView.Bag(m) : null;
        HasAbout = music != null && music.TryGetValue("infoVisible", out var shown) && Rt.ToBoolean(shown);
        (Title, Writer, About) = music != null ? (S(music, "title"), S(music, "writer"), S(music, "info")) : ("", "", "");
        Blueprint = d.TryGetValue("blueprintInfo", out var b) ? S(MeratMarketView.Bag(b), "imagePath") : "";
    }
}

public sealed partial class MeratMarketView
{
    public MarketFigure Figure { get; } = new();

    /// <summary>The figure's controls and icons as they are now.</summary>
    internal void ShowFigure(int model, object data) { Figure.Take(model, Bag(data)); Moved(MarketChange.Preview); }
    internal void ShowWorn(IEnumerable<MarketWorn> worn) { Figure.worn.Clear(); Figure.worn.AddRange(worn); Moved(MarketChange.Icons); }
    internal void FigureMoved() => Moved(MarketChange.Preview);

    /// <summary>The player's character, or the body of the other gender.</summary>
    public void PickModel(int model)
    {
        if (!Figure.Radio || model is not (0 or 1) || model == Figure.Model) return;
        // the player's character has its own clothes, the other body a skin to choose
        (Figure.Model, Figure.CanWearOwn, Figure.HasSkins) = (model, model == 0, model == 1);
        Tell("onChangeModel", model);
        Moved(MarketChange.Preview | MarketChange.Icons);
    }
    public void PickColoring() { if (!Figure.HasColoring) return; Figure.Coloring = !Figure.Coloring; Tell("onCheckPreviewColoring", Figure.Coloring); Moved(MarketChange.Preview); }
    public void PickOwnClothes() { if (Figure.CanWearOwn) Tell("onClickShowMyEquip"); }
    public void PickBare() { if (Figure.CanBare) Tell("onClickUnequipAll"); }
    public bool CanBuyWorn => Figure.worn.Count > 0;
    /// <summary>Opens one bill with all the figure tries on.</summary>
    public void PickBuyWorn() { Tell("onClickBuyEquipAll"); }
    public void PickTakeOff(MarketWorn w) { if (w != null) Tell("onUnEquip", w.Slot); }
    /// <summary>Shows once more what the offer plays.</summary>
    public Action<int> OpenWorn = static _ => { };
    public void PickWorn(MarketWorn w) { if (w is { Opens: true }) OpenWorn(w.Slot); }
    public void PickSkin(int at)
    {
        if (!Figure.HasSkins || (uint)at >= (uint)Figure.Skins.Count || at == Figure.Skin) return;
        Figure.Skin = at;
        Tell("OnAvatarSkinColor", (double)Figure.Skins[at].First, (double)Figure.Skins[at].Second);
        Moved(MarketChange.Preview);
    }
    public void PickPose(int pose) { if (!Figure.HasPoses || pose < 0) return; Figure.Pose = pose; Tell("OnAvatarClickPose", pose); Moved(MarketChange.Preview); }
    public void SetGround(double part) { part = Math.Clamp(part, 0, 1); if (part == Figure.Ground) return; Figure.Ground = part; Moved(MarketChange.Preview); }

    // ---- turning the figure, as the movie reports it
    public void FigureDown(int button) => Tell("OnAvatarMouseDown", button);
    public void FigureMove(int button, double x, double y) => Tell("OnAvatarMouseMove", button, x, y);
    public void FigureUp() => Tell("OnAvatarMouseUp");
    public void FigureWheel(int steps) => Tell("OnAvatarMouseWheel", steps);

    // ---- the music
    public Action MusicPressed = static () => { }, MusicRewound = static () => { }, MusicSought = static () => { };
    public void PickPlay() { if (!Figure.HasMusic) return; Figure.Playing = !Figure.Playing; MusicPressed(); Moved(MarketChange.Preview); }
    public void PickRewind() { if (Figure.HasMusic) MusicRewound(); }
    public void SeekMusic(int second)
    {
        if (!Figure.HasMusic) return;
        Figure.Second = Math.Clamp(second, 0, Figure.Seconds);
        MusicSought();
        Moved(MarketChange.Preview);
    }
    public Action ModelHousePressed = static () => { };
    public void PickModelHouseShown() { if (Figure.Blueprint.Length > 0) ModelHousePressed(); }
}
