using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>The options. It presses Apply, so it only runs on an options file and a user folder of its own; what a script applies it
/// also puts back.</summary>
public sealed class OptionBehaviour : BehaviourWindow
{
    GameOptionHost Host => Field<GameOptionHost>("optionHost");
    GameOptionController Options => Host?.Movie;
    OptionWindow Win => Options?.Native as OptionWindow;

    public override MovieDialog Dialog => Field<OptionView>("optionView")?.Movie;
    public override IEnumerable<object> Askers => new object[] { Options, Host };
    /// <summary>The view takes the closed window away itself.</summary>
    public override ICollection<string> Ignored => new[] { "Unloaded" };
    public override bool PlacesMove => true;

    public override async Task Prepare()
    {
        if (Array.IndexOf(OS.GetCmdlineUserArgs(), "--options-file") < 0 || OS.GetName() == "Linux" && string.IsNullOrEmpty(OS.GetEnvironment("XDG_DATA_HOME")))
            throw new InvalidOperationException("the options need --options-file and a user folder of their own (XDG_DATA_HOME): Apply would write the shared settings");
        for (int i = 0; i < 1200 && Field<Control>("uiRoot") == null; i++) await Driver.Frames(1);
        await Driver.Seconds(2);
        // the window has a layer of its own above the game's
        Field<Control>("uiRoot").Visible = false;
        Settings.ScreenReader = false;
    }

    public override void Fresh() { }
    public override void Open() => Call("OpenGameOption", 0);
    public override void CloseAtOnce() { if (Dialog != null) Options.CloseAtOnce(); }

    static Vector2 Middle(OptionBox b) => new((float)(b.X + b.Width / 2), (float)(b.Y + b.Height / 2));
    static Rect2 Box(OptionBox b) => new((float)b.X, (float)b.Y, (float)b.Width, (float)b.Height);

    public override Rect2 Area => new(0, 0, (float)OptionWindow.Width, (float)OptionWindow.Height);

    static readonly Dictionary<string, OptionBox> Buttons = new()
    {
        ["close"] = OptionWindow.CloseBox, ["defaults"] = OptionWindow.DefaultsBox, ["apply"] = OptionWindow.ApplyBox, ["ok"] = OptionWindow.OkBox,
        ["search"] = OptionWindow.SearchBox, ["search go"] = OptionWindow.GoBox, ["found"] = OptionWindow.HitsBox,
    };

    static readonly Dictionary<string, OptionKind> Kinds = new()
    {
        ["check"] = OptionKind.Check, ["radio"] = OptionKind.Radio, ["slider"] = OptionKind.Slider, ["list"] = OptionKind.Drop, ["button"] = OptionKind.Button,
    };

    IEnumerable<OptionControl> Rows(string kind) => Win.Rows.Where(c => c.Shown && c.Kind == Kinds[kind]);

    public override IEnumerable<WindowPart> Parts
    {
        get
        {
            foreach (var (name, b) in Buttons) yield return new(name, -1, Box(b));
            yield return new("title", -1, new(0, 0, (float)OptionWindow.Width, (float)OptionWindow.GroupY), Runs: true);   // a light runs along it
            if (Win is not { } w) yield break;
            if (w.MenuOpen) yield return new("open list", -1, Box(w.MenuBox));
            for (int i = 0; i < w.Form.Groups.Count; i++) yield return new("group", i, Box(w.Box(new(OptionSpot.Group, i))));
            for (int i = 0; i < (w.Form.CurrentGroup?.Sheets.Count ?? 0); i++) yield return new("sheet", i, Box(w.Box(new(OptionSpot.Sheet, i))));
            foreach (string kind in Kinds.Keys)
            {
                int n = 0;
                foreach (var c in Rows(kind))
                {
                    var b = w.BoxOf(c);
                    if (OptionWindow.View.Holds(b.X, b.Y)) yield return new(kind, n, Box(b));
                    n++;
                }
            }
            yield return new("bar", -1, new((float)w.Scroll.X, (float)w.Scroll.Y, (float)w.Scroll.Width, (float)(w.Scroll.Track + 2 * w.Scroll.Arrow)));
            yield return new("page", -1, Box(OptionWindow.View));
        }
    }

    public override Vector2 Place(string kind, int i)
    {
        if (Buttons.TryGetValue(kind, out var fixedBox)) return Middle(fixedBox);
        if (kind == "title") return new(280, 30);
        if (kind == "page") return new((float)(OptionWindow.ViewX + 470), (float)(OptionWindow.ViewY + (i < 0 ? 300 : i)));
        if (Win is not { } w) return new(340, 30);
        var s = w.Scroll;
        double along = s.X + s.Width / 2;
        switch (kind)
        {
            case "group": return Middle(w.Box(new(OptionSpot.Group, i)));
            case "sheet": return Middle(w.Box(new(OptionSpot.Sheet, i)));
            case "cell": return Middle(w.Box(new(OptionSpot.Cell, i)));
            case "menu row": return w.MenuOpen ? Middle(w.Box(new(OptionSpot.MenuRow, i))) : new(340, 30);
            case "bar up": return new((float)along, (float)(s.Y + s.Arrow / 2));
            case "bar down": return new((float)along, (float)(s.Y + s.Arrow * 1.5 + s.Track));
            case "bar thumb": return new((float)along, (float)(s.ThumbY + s.ThumbHeight / 2));
            case "bar track": return new((float)along, (float)(s.Y + s.Arrow + s.Track * i / 100));
        }
        // "slider 1": the second one of the page; "track 1": its line, at the far end
        bool track = kind == "track";
        if (!track && !Kinds.ContainsKey(kind)) throw new ArgumentException("no part " + kind);
        // a page without one: a place where nothing is
        if (Rows(track ? "slider" : kind).ElementAtOrDefault(i) is not { } c) return new(340, 30);
        var b = w.BoxOf(c);
        if (track) return new((float)(b.X + OptionWindow.SliderLead + OptionWindow.RangeOf(c) * .9), (float)(b.Y + 10));
        if (kind == "slider") return new((float)(b.X + OptionWindow.ThumbAt(c) + 11), (float)(b.Y + 10));
        return kind is "check" or "radio" ? new((float)(b.X + 10), (float)(b.Y + b.Height / 2)) : Middle(b);
    }

    /// <summary>The settings of the first pages, as the dialog reads them from whichever window is open.</summary>
    static readonly string[] Checks = { "m_displayMyName", "m_displayNpcName", "m_displayMonsterName", "m_displayMyHpGauge", "m_disablePartyRequest", "m_disableTradeRequest", "m_bMuteAll" };
    static readonly string[] Sliders = { "m_cameraFovStep", "m_cameraLooseStep", "m_effectStep", "m_charSoundStep", "m_damageEffectAlphaStep" };

    public override IEnumerable<(string, string)> State()
    {
        if (Options is not { IsClosed: false } c || Dialog == null) yield break;
        yield return ("page", c.Dialog.Tab.ToString());
        foreach (string name in Checks) if (c.Controls.IsSelected(name) is { } on) yield return (name, on ? "on" : "off");
        foreach (string name in Sliders) if (c.Controls.GetValue(name) is { } value) yield return (name, value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
    }

    public override string[] Script => new[]
    {
        "over group 1; over sheet 1; over defaults; over apply; over ok; over search; over search go; over found; over close; over check 0; over slider 0; over list 0; out",
        "click group 1; click sheet 1; click sheet 0; click group 2; click group 0; click group 3; click group 1; out",
        "click check 0; over check 1; click check 0; click check 1; click apply; click check 1; click apply; out",
        "pull slider 0 by 60,0; pull slider 0 by -400,0; pull slider 0 by 400,0; click track 0; wheel slider 0 -1; press slider 0; over page; release; out",
        "click list 0; over menu row 1; click menu row 1; click list 0; key Escape; click list 0; click page; click list 0; click list 0; out",
        "click group 1; wheel page -1; wheel page -3; wheel page 2; pull bar thumb by 0,120; click bar track 95; click bar track 2; press bar down; release; click bar up; out",
        "click search; type display; click search go; out; click found; over menu row 1; click menu row 1; out",
        "click search; type zzzz; key Enter; click search; key Escape; out",
        "click sheet 3; over radio 2; click radio 1; click radio 0; click radio 4; click radio 1; click defaults; out",
        "press ok; over page; release; press close; out; release; click group 1; reopen; key Escape; reopen; click close",
        "click check 0; click close; reopen; click check 0; key Escape; reopen; click ok; reopen",
        "pull title by 60,40; pull title by -900,0; pull title by 0,900; reopen",
    };

    /// <summary>Never Apply or OK: what a walk changed would stay for the next play.</summary>
    public override string Wander(Random r)
    {
        string row = Pick(r, "check ", "check ", "radio ", "slider ", "list ") + r.Next(5);
        return r.Next(14) switch
        {
            0 or 1 => "click group " + r.Next(5),
            2 or 3 => "click sheet " + r.Next(4),
            4 or 5 => "click check " + r.Next(8),
            6 => "click list " + r.Next(3),
            7 => "click menu row " + r.Next(4),
            8 => $"pull slider {r.Next(4)} by {r.Next(-200, 200)},0",
            9 => "over " + row,
            10 => "wheel page " + Pick(r, "-1", "-4", "3"),
            11 => Pick(r, "pull bar thumb by 0,80", "pull bar thumb by 0,-200", "click bar track 90", "click bar track 5"),
            12 => Pick(r, "press " + row, "release", "out", "key Escape"),
            _ => Pick(r, "reopen", "click radio 1", "click radio 0", "click search", "type a"),
        };
    }
}
