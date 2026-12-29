using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>The character window over the offline character: what it wears, its titles and its stat points.</summary>
public sealed class CharacterBehaviour : BehaviourWindow
{
    MyInfoController Info => Field<MyInfoController>("myInfo");
    CharacterWindow Win => Info?.Native as CharacterWindow;
    MyCharacter me;
    AttributePointMessage.Stats points;

    public override MovieDialog Dialog => Field<MovieDialog>("myInfoMovie");
    public override IEnumerable<object> Askers => new object[] { Info };
    public override ICollection<string> Ignored => new[] { "Unloaded", "ShieldChanged", "AvatarBuffsDirty" };
    /// <summary>The marks beside the name and the button of the stats stand where their texts end.</summary>
    public override bool PlacesMove => true;

    public override async Task Prepare()
    {
        for (int i = 0; i < 1200 && Field<UiModel>("hudModel")?.ItemSlotSources == null; i++) await Driver.Frames(1);
        await Driver.Seconds(2);
        CharacterFolder.Shot = new CharacterFolder(1, 2);
        me = (MyCharacter)Call("OfflineMe");
        me.Dead = false;
        points = new AttributePointMessage.Stats(20, new (byte, int)[] { (0, 3), (1, 2) });
        if (Field<Task>("characterArtStarted") == null) Call("PrepareCharacterArt");
        for (int i = 0; i < 2400 && Field<Task>("characterArtStarted") is { IsCompleted: false }; i++) await Driver.Frames(1);
    }

    public override void Fresh()
    {
        CharacterFolder.Shot.Delete("MyInfoDialog.xml");
        me.StatPoints.Apply(points);
    }

    public override void Open() => Call("OpenMyInfo");
    public override void CloseAtOnce() { if (Dialog != null) Info.CloseAtOnce(); }

    static Vector2 At(double x, double y) => new((float)x, (float)y);
    static Rect2 Box(double x, double y, double w, double h) => new((float)x, (float)y, (float)w, (float)h);

    static readonly Dictionary<string, CharacterSpot> Buttons = new()
    {
        ["close"] = CharacterSpot.Close, ["screenshot"] = CharacterSpot.Screenshot, ["picture"] = CharacterSpot.Picture, ["motto"] = CharacterSpot.Motto,
        ["symbol"] = CharacterSpot.Symbol, ["news"] = CharacterSpot.News, ["wedding"] = CharacterSpot.Wedding, ["closet"] = CharacterSpot.Closet,
        ["stats"] = CharacterSpot.Detail, ["reset"] = CharacterSpot.Reset,
    };

    /// <summary>With the stat list beside it, open or not.</summary>
    public override Rect2 Area => Box(0, 0, CharacterWindow.WideWidth, CharacterWindow.Height);

    public override IEnumerable<WindowPart> Parts
    {
        get
        {
            // only the native window has places of its own; the movie's parts are named by the ones that stand still
            foreach (var (name, spot) in Buttons)
                if (Win is { } w && w.Shown(spot)) { var b = w.Box(spot); yield return new(name, -1, Box(b.X, b.Y, b.Width, b.Height)); }
            yield return new("title", -1, Box(CharacterWindow.TitleX, CharacterWindow.TitleY, 174, CharacterWindow.TitleHeight));
            yield return new("title bar", -1, Box(0, 0, Win?.Width ?? CharacterWindow.NarrowWidth, CharacterWindow.BarHeight), Runs: true);   // a light runs along it
            for (int i = 0; i < 4; i++) yield return new("tab", i, Box(CharacterWindow.TabX + i * CharacterWindow.TabStep, CharacterWindow.TabY, CharacterWindow.TabWidth, CharacterWindow.TabHeight));
            for (int i = 0; i < CharacterWindow.MaxSlots; i++) { var (x, y) = CharacterWindow.SlotPlace(i, false); yield return new("slot", i, Box(x, y, CharacterWindow.SlotSize, CharacterWindow.SlotSize)); }
            yield return new("figure", -1, Box(CharacterWindow.AvatarX, CharacterWindow.AvatarY, CharacterWindow.AvatarWidth, CharacterWindow.AvatarHeight), true);
            foreach (var (name, y) in Scores) yield return new(name, -1, Box(CharacterWindow.ScoreX, y, CharacterWindow.ScoreWidth, 50));
            for (int i = 0; i < CharacterWindow.PointRows; i++) yield return new("point", i, Box(CharacterWindow.PointX, CharacterWindow.PointY + i * CharacterWindow.PointStep, CharacterWindow.PointWidth, CharacterWindow.PointStep));
            yield return new("points left", -1, Box(CharacterWindow.LeftX, CharacterWindow.LeftY, CharacterWindow.LeftWidth, CharacterWindow.LeftHeight));
            yield return new("stat bar", -1, Box(CharacterWindow.StatBarX, CharacterWindow.StatBarY, CharacterWindow.StatBarWidth, CharacterWindow.StatBarHeight));
            var list = Box(CharacterWindow.StatX, CharacterWindow.StatY, CharacterWindow.StatWidth, CharacterWindow.StatHeight);
            if (Win?.Wide == true && Canvas<CharacterCanvas>() is { } canvas)
                foreach (var box in canvas.LongStats().Select(b => b.Grow(2).Intersection(list)).Where(b => b.HasArea())) yield return new("long value name", -1, box);
            yield return new("stat list", -1, Box(CharacterWindow.StatX, CharacterWindow.StatY, CharacterWindow.StatWidth, CharacterWindow.StatHeight));
        }
    }

    static readonly (string, double)[] Scores = { ("item level", 270), ("attack", 329), ("defence", 386) };

    public override Vector2 Place(string kind, int i)
    {
        if (Buttons.TryGetValue(kind, out var spot))
        {
            if (Win is not { } w || !w.Shown(spot)) return At(400, 40);
            var b = w.Box(spot);
            return At(b.X + b.Width / 2, b.Y + b.Height / 2);
        }
        foreach (var (name, y) in Scores) if (name == kind) return At(CharacterWindow.ScoreX + 109, y + 25);
        switch (kind)
        {
            case "tab": return At(CharacterWindow.TabX + i * CharacterWindow.TabStep + 40, CharacterWindow.TabY + 16);
            case "slot": { var (x, y) = CharacterWindow.SlotPlace(i, Win?.Badges == true); return At(x + 33, y + 33); }
            case "figure": return At(CharacterWindow.AvatarX + 206, CharacterWindow.AvatarY + 200);
            case "title": return At(CharacterWindow.TitleX + 80, CharacterWindow.TitleY + 15);
            case "title row": return At(CharacterWindow.ListX + 60, CharacterWindow.ListY + (i + .5) * CharacterWindow.ListRow);
            case "point": return At(CharacterWindow.PointX + 60, CharacterWindow.PointY + (i + .5) * CharacterWindow.PointStep);
            case "plus": return At(CharacterWindow.PointX + CharacterWindow.PlusX + 10, CharacterWindow.PointY + i * CharacterWindow.PointStep + 11);
            case "points left": return At(CharacterWindow.LeftX + 60, CharacterWindow.LeftY + 12);
            case "job": return At(CharacterWindow.JobX + 40, CharacterWindow.JobY + 11);
            case "level": return At(CharacterWindow.JobX + 40, CharacterWindow.LevelY + 11);
            case "trophies": return At(CharacterWindow.TrophyRight - i, CharacterWindow.TrophyY + 13);
            case "stat list": return At(CharacterWindow.StatX + 120, CharacterWindow.StatY + (i < 0 ? 300 : i));
            case "stat thumb": return At(CharacterWindow.StatBarX + 5, CharacterWindow.StatBarY + (Win?.StatThumbY ?? 0) + 20);
            case "stat track": return At(CharacterWindow.StatBarX + 5, CharacterWindow.StatBarY + CharacterWindow.StatBarHeight * (i < 0 ? 95 : i) / 100);
            case "bar": return At(330, 20);
            default: throw new ArgumentException("no part " + kind);
        }
    }

    public override IEnumerable<(string, string)> State()
    {
        if (Info is not { } c || Dialog == null) yield break;
        yield return ("tab", c.Tab.ToString());
        yield return ("points left", me.StatPoints.Remaining.ToString());
    }

    public override void Server(string what)
    {
        switch (what)
        {
            case "point": me.StatPoints.Apply(new AttributePointMessage.Stats(20, points.Points.Select((p, i) => i == 0 ? (p.Stat, p.Points + 1) : p).ToArray())); break;
            case "points gone": me.StatPoints.Apply(new AttributePointMessage.Stats(5, points.Points)); break;
            default: base.Server(what); break;
        }
        // the game shows new numbers 100 ms later by the PC's clock, which the frames of the check do not follow
        OS.DelayMsec(110);
    }

    public override string[] Script => new[]
    {
        "over slot 0; over slot 5; over slot 10; over tab 1; over tab 2; over title; over screenshot; over picture; over motto; over symbol; over news; over closet; over stats; over reset; over close; out",
        "over item level; over attack; over defence; over job; over level; over point 0; over point 3; over plus 0; over points left; over figure; over trophies 10; over trophies 40; out",
        "click tab 1; over slot 1; click tab 2; over slot 0; click tab 3; click tab 0; out; click tab 1; reopen",
        "click title; over title row 1; click title row 1; click title; click title; click title; wheel title row 2 -1; wheel title row 2 -3; click title row 0; click title; click slot 3; out",
        "click stats; wheel stat list -1; wheel stat list -4; wheel stat list 2; pull stat thumb by 0,200; click stat track 95; click stat track 3; over stat list 100; wheel figure -1; out; reopen; click stats; click stats; out",
        "click plus 0; click plus 1; server point; click plus 0; click plus 5; server points gone; over plus 0; click plus 0; click reset; out",
        "right slot 0; right slot 5; double slot 1; shift-click slot 1; click slot 2; drag slot 0 -> outside; drag slot 1 -> slot 2; out",
        "click picture; click motto; click symbol; click news; click closet; out",
        "press close; over figure; release; key Escape; reopen; click close; reopen; pull bar by 60,40; pull bar by -900,0; reopen",
        "drag figure -> tab 1; drag figure -> item level; wheel figure 2; out",
    };

    public override string Wander(Random r)
    {
        string slot = "slot " + r.Next(12), tab = "tab " + r.Next(4), plus = "plus " + r.Next(6), row = "title row " + r.Next(6);
        string small = Pick(r, "stats", "title", "picture", "motto", "symbol", "news", "closet", "reset");
        return r.Next(16) switch
        {
            0 or 1 or 2 => "click " + tab,
            3 or 4 => "click " + small,
            5 => "click stats",
            6 => "click title",
            7 => "click " + row,
            8 or 9 => "click " + plus,
            10 => "over " + Pick(r, slot, tab, plus, small, row, "attack", "item level"),
            11 => Pick(r, "right ", "double ", "click ") + slot,
            12 => "wheel " + Pick(r, "stat list", row, "figure") + " " + Pick(r, "-1", "-5", "3"),
            13 => Pick(r, "pull stat thumb by 0,100", "pull stat thumb by 0,-300", "click stat track 95", "click stat track 3"),
            14 => Pick(r, "press " + small, "release", "out"),
            _ => Pick(r, "reopen", "server point", "server points gone"),
        };
    }
}
