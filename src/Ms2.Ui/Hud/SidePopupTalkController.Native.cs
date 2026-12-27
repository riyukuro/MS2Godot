namespace Ms2.Ui.Hud;

public sealed partial class SidePopupTalkController
{
    /// <summary>The popups drawn without their movie; null while the movie shows them.</summary>
    public NativeSidePopup Native { get; private set; }

    NativeSidePopup NewNative() => new(Host, PartHost.Entity, () => (uint)Ticks(), end => (int)GetUserValue("getExpireDuration", [end]))
    {
        Came = p =>
        {
            Speak((int)p.Kind, p.Voice);
            if (p.Sound.Length > 0) SystemSound?.Invoke(p.Sound);
        },
        Gone = kind => HideComplete((int)kind),
        ShownName = ShownName,
        EnterWar = () => EnterFieldWar?.Invoke(),
        EnterWedding = EnterWedding,
    };

    /// <summary>What a popup shows, from the same members its movie gets; null for a kind the movie does not know.</summary>
    static NativeSidePopup.Popup PopupOf(Dictionary<string, object> members, SidePopupTalkParam given)
    {
        var kind = (NativeSidePopup.Kind)(int)members["type"];
        if (kind is < NativeSidePopup.Kind.Talk or > NativeSidePopup.Kind.Wedding) return null;
        int lasts = (int)Math.Round((int)members["duration"] * 60 / 1000.0);
        string illust = Text("illust");
        return new NativeSidePopup.Popup
        {
            Kind = kind, Text = Text("msg"), Movie = Text("movie"), Voice = Text("voice"), Sound = Text("sound"), Map = Text("mapName"),
            Picture = illust.Length == 0 ? "" : $"img://icon:Data\\Resource\\Image\\{Folder(kind)}\\{illust}.png",
            Tile = Text("mapTile") is { Length: > 0 } tile ? "img://icon:" + tile : "",
            Volume = members.TryGetValue("volume", out object v) ? (double)v : 0,
            Expire = Text("expire"), Number = Text("userValue"), Hall = Text("hall"), Date = Text("date"), Groom = Extra("groom"), Bride = Extra("bride"), Npc = Text("npc"),
            Several = Text("weddingType") == "2",
            // a movie without a time goes on to its end
            Lasts = kind == NativeSidePopup.Kind.Movie && lasts <= 0 ? null : Math.Max(0, lasts),
        };

        string Text(string name) => members.TryGetValue(name, out object v) ? v as string ?? "" : "";
        string Extra(string name)
        {
            foreach (var (key, value) in given.Extra) if (key == name) return value ?? "";
            return "";
        }
    }

    public override void OnStreamerModeChanged() => Native?.MarkAll();

    static string Folder(NativeSidePopup.Kind kind) => kind switch
    {
        NativeSidePopup.Kind.CutIn => @"Quest\CutIn",
        NativeSidePopup.Kind.Bottom => @"Quest\Portrait",
        _ => @"Quest\popupIllust",
    };

    // ---- the switch between the two forms

    /// <summary>A popup that was given and is not over, with the words it shows.</summary>
    readonly record struct Given(SidePopupTalkParam Param, string Text);

    readonly List<Given> given = new();
    SidePopupTalkParam[] kept;

    /// <summary>The movie tells of every popup's end but the wedding hall's; those with an entry stay until their time is over.</summary>
    void Keep(SidePopupTalkParam p, string text)
    {
        given.RemoveAll(g => g.Param.Kind == p.Kind);
        given.Add(new(p, text));
    }

    void Forget(int kind)
    {
        if (kind is not (FieldWarKind or WeddingKind)) given.RemoveAll(g => g.Param.Kind == kind);
    }

    /// <summary>The popups that show or wait come again in the next load, without their voice and sound (the option that says who draws
    /// them was switched).</summary>
    public void KeepPopups() => kept = given
        .Where(g => !long.TryParse(g.Param.Expire, out long end) || end > ServerTime())
        .Select(g => g.Param with { Scripts = [], Text = g.Text, Sound = "", Script = "" }).ToArray();
}
