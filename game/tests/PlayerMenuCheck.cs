using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>Display check (res://tests/player_menu.tscn, args as <see cref="WindowDriver"/>): the menu of another player, a pet and a chat line in the
/// original's look, over a HudScene without a session. With <c>--window-ui=classic</c> the movie shows the same menus.</summary>
public partial class PlayerMenuCheck : Node
{
    public override void _Ready() => WindowDriver.Start(this, new PlayerMenuDriver { Name = "PlayerMenuDriver" }, "1280x720");
}

public partial class PlayerMenuDriver : WindowDriver
{
    protected override string Title => "player menu";
    PopupMenuController Menu => Field<PopupMenuController>("popupMenu");
    MovieDialog Movie => Field<MovieDialog>("popupMovie");
    PlayerMenuCanvas Canvas => Movie?.View?.Native as PlayerMenuCanvas;
    PlayerMenuWindow Win => Canvas?.Window;
    const string LongName = "WWWWWWWWWWWW";
    float x = 900, y = 500;
    Vector2 Stage => new((float)Movie.Player.StageW, (float)Movie.Player.StageH);

    PopupMenuController Fresh()
    {
        var c = (PopupMenuController)Call("EnsurePopupMenu");
        c.ClosePopup();
        c.WorldToMovie = _ => (x, y);
        c.ScreenPlace = _ => null;
        c.InOwnHome = c.WeddingEnabled = () => true;
        c.PlayerInField = _ => true;
        return c;
    }

    string picture = "";
    /// <summary>The longest menu: another player in the own home, who is in no list.</summary>
    void Player(string name, int job, int trophy) => Fresh().OpenOnFieldPc(77, 2, new PopupMenuTarget
    { Name = name, CharacterId = 4002, Alive = true, Level = 60, JobCode = job, Trophy = trophy, Image = picture });
    void Player() => Player("Adventurer", 10, 1234);
    void Talker() => Fresh().OpenForChatUser(x, y, 5002, 4002, "Adventurer", "", Field<UiModel>("hudModel").Player);
    void Copy() => Fresh().OpenForCopyLine(x, y, "a line of the chat");
    void Pet() => Fresh().OpenOnFieldPet(78, false, new PopupMenuTarget { Name = "Adventurer", CharacterId = 4002, Alive = true },
        new PopupPetInfo(5002, 4002, "Adventurer", 9));

    /// <summary>Where the menu lies on its stage: its own place, or the movie's list with its head.</summary>
    void Say(string what)
    {
        if (Win is { } w) { GD.Print(FormattableString.Invariant($"   {what}: {w.X:0.#},{w.Y:0.#} {PlayerMenuWindow.Width}x{w.Height}, {w.Lines.Count} lines, stage {Stage}")); return; }
        if (Menu.ShownList is AsDisplayObject list)
        {
            var b = list.GetBounds(null);
            GD.Print(FormattableString.Invariant($"   {what}: {b.X:0.#},{b.Y:0.#} {b.W:0.#}x{b.H:0.#}, stage {Stage}"));
        }
    }

    bool IsOpen => Menu is { IsClosed: false };

    protected override async Task Walk()
    {
        bool native = !Settings.OriginalInventory;
        Quiet();
        picture = PictureOf();
        await Cost(Player, () => Menu.ClosePopup());
        await Cost(Talker, () => Menu.ClosePopup());
        foreach (var (name, open) in new (string, Action)[]
                 { ("player", Player), ("long name", () => Player(LongName, 500, 1234567)), ("talker", Talker), ("one line", Copy), ("pet", Pet) })
        {
            open();
            Check(IsOpen && Canvas != null == native, name + ": the menu is open in the chosen form");
            if (!IsOpen) continue;
            await Away();
            await Seconds(0.8);
            Say(name);
            await Shot(name);
            if (native) { InStage(name); await Align(name); if (Win.Head.Profile) await TrophyLine(name); }
        }
        foreach (var (name, at) in new[] { ("bottom right", Stage - Vector2.One * 20), ("top left", Vector2.One * 5) })
        {
            (x, y) = (at.X, at.Y);
            foreach (var (kind, open) in new (string, Action)[] { ("player", Player), ("talker", Talker) })
            {
                open();
                await Away();
                await Seconds(0.8);
                Say($"{name} {kind}");
                await Shot($"{name} {kind}");
                if (native) InStage(name);
            }
        }
        (x, y) = (900, 500);
        if (!native) return;
        await Lines();
        await Beside();
        await Switch();
        await Options();
        Menu.ClosePopup();
        await Seconds(0.5);
        await Rests(Canvas, () => Win.Dirty);
        Player();
        await Rests(Canvas, () => Win.Dirty);
    }

    protected override async Task Looks()
    {
        Quiet();
        picture = PictureOf();
        foreach (var (name, open) in new (string, Action)[] { ("player", Player), ("talker", Talker), ("pet", Pet) })
        {
            open();
            await Away();
            await Seconds(0.8);
            await Shot(name);
            InStage(name);
            if (Win.Head.Profile) await TrophyLine(name);
        }
        Menu.ClosePopup();
    }

    /// <summary>A picture of the game's data in place of a portrait, which comes from the server.</summary>
    string PictureOf() => new ItemDataTable(PackSet.Shared(Settings.DataDir)).Get(11400743)?.IconPath ?? "";

    void InStage(string name)
    {
        var (w, s) = (Win, Stage);
        Check(w.X >= 0 && w.Y >= 0 && w.X + PlayerMenuWindow.Width <= s.X + 0.01 && w.Y + w.Height <= s.Y + 0.01, name + ": the menu lies on the screen");
    }

    /// <summary>The words of the lines and the name stand in the middle of the menu.</summary>
    async Task Align(string name)
    {
        var (w, (ink, near)) = (Win, await Drawn(Movie));
        double middle = w.X + PlayerMenuWindow.Width / 2;
        for (int i = 0; i < w.Lines.Count; i++)
        {
            var b = ink($"{name} line {i}", w.X + 12, w.Y + w.LineY(i) + 4, PlayerMenuWindow.Width - 24, PlayerMenuWindow.LineHeight - 8, 12);
            Same($"{name}: the middle of line {i}", b.GetCenter().X, middle, near + 1.5);
        }
        if (w.Head.Profile) return;
        var n = ink(name + " name", w.X + 12, w.Y + 8, PlayerMenuWindow.Width - 24, 24, 60);
        Same(name + ": the name's middle", n.GetCenter().X, middle, near + 1.5);
    }

    /// <summary>The trophy number stands beside its sign, clear of the white lines below, with large letters too.</summary>
    async Task TrophyLine(string name)
    {
        var (w, (ink, near)) = (Win, await Drawn(Movie));
        double middle = w.X + PlayerMenuWindow.Width / 2, top = w.Y + 163, room = PlayerMenuWindow.ProfileHead - 163;
        var number = ink(name + " trophy number", middle, top, 40, room, 60);
        double number0 = number.Position.Y - w.Y, number1 = number.End.Y - w.Y;
        GD.Print(FormattableString.Invariant($"   {name}: the trophy number from {number0:0.0} to {number1:0.0} of {PlayerMenuWindow.ProfileHead}"));
        Check(number1 <= PlayerMenuWindow.ProfileHead - 1.5, name + ": the trophy number is clear of the lines");
        // the sign is the first thing drawn on that line; the movie's number has its middle within a pixel of the sign's
        var line = ink(name + " trophy line", w.X + 12, top, PlayerMenuWindow.Width - 24, room, 60);
        var sign = ink(name + " trophy sign", line.Position.X - 1, top, 14, room, 60);
        GD.Print(FormattableString.Invariant($"   {name}: the trophy sign from {sign.Position.Y - w.Y:0.0} to {sign.End.Y - w.Y:0.0}"));
        Same(name + ": the trophy number's middle beside its sign", number.GetCenter().Y, sign.GetCenter().Y, near + 0.5);
    }

    (double, double, double, double) LineBox(int i) => (Win.X + PlayerMenuWindow.LineX, Win.Y + Win.LineY(i), PlayerMenuWindow.LineWidth, PlayerMenuWindow.LineHeight);

    /// <summary>The pointer lights a line; a press let go elsewhere picks none; a click sends that line's number once and the menu goes.</summary>
    async Task Lines()
    {
        Player();
        await Seconds(0.6);
        var picked = new System.Collections.Generic.List<int>();
        var pick = Win.Picked;
        Win.Picked = id => picked.Add(id);
        await Move(At(Movie, LineBox(1)));
        await Seconds(0.4);
        Check(Win.StateOf(1) == "over" && Win.StateOf(0) == "up", "the line under the pointer is lit");
        await Shot("lit");
        int want = Win.Lines[2].Id;
        await Click(At(Movie, LineBox(2)), 2);
        await Frames(2);
        Check(picked.SequenceEqual(new[] { want }), $"a double click picks the line once: {string.Join(",", picked)}, not {want}");
        Check(await Until(() => !IsOpen, 1), "the menu is closed after the pick");
        Win.Picked = pick;
        await Seconds(0.4);
        Check(!Win.Shows, "and gone from the screen");
    }

    async Task Beside()
    {
        Player();
        await Seconds(0.6);
        await Click(At(Movie, (Win.X + 60, Win.Y + 60, 1, 1)));
        await Frames(3);
        Check(IsOpen, "a press on the picture leaves the menu open");
        await Click(At(Movie, (Win.X - 60, Win.Y + 60, 1, 1)));
        await Frames(3);
        Check(!IsOpen, "a press beside closes it");
        Player();
        await Frames(2);
        Check(IsOpen, "it opens again while the last one slides out");
        await Press(Key.Escape);
        await Frames(3);
        Check(!IsOpen, "Esc closes it");
    }

    /// <summary>The text size and a screen reader while the menu is open: it stays, the letters grow, and it goes back.</summary>
    async Task Options()
    {
        Player();
        await Seconds(0.8);
        int was = Settings.TextSize;
        async Task<float> Letters()
        {
            await Seconds(0.3);
            var (w, (ink, _)) = (Win, await Drawn(Movie));
            return ink("trophy number", w.X + PlayerMenuWindow.Width / 2, w.Y + 163, 40, PlayerMenuWindow.ProfileHead - 163, 60).Size.Y;
        }
        Settings.TextSize = 100;
        float small = await Letters();
        Settings.TextSize = 150;
        float large = await Letters();
        Check(IsOpen && large > small, $"the open menu's trophy number grows with the text size (a line's field has no room to): {small:0.0} to {large:0.0}");
        await Align("text 150");
        await Shot("text 150");
        // a name made smaller to fit stands on the same middle as one with room
        async Task<(double Middle, double Near)> Middle(string name)
        {
            Player(name, 500, 1234);
            await Seconds(0.8);
            var (w, (ink, near)) = (Win, await Drawn(Movie));
            var letters = ink("name " + name, w.X + PlayerMenuWindow.Width / 2 - 30, w.Y + 141, 60, 21, 60);
            return (letters.GetCenter().Y - (float)w.Y, near);
        }
        var (roomy, close) = await Middle("WWW");
        var (tight, _) = await Middle(LongName);
        await Shot("text 150 longest");
        Check(Math.Abs(tight - roomy) <= close + 0.3, $"the longest name stands as high as a short one: {tight:0.0}, {roomy:0.0}");
        Player();
        await Seconds(0.8);
        Settings.TextSize = 100;
        float again = await Letters();
        Check(Math.Abs(again - small) < 0.6, $"and go back: {again:0.0}");
        Settings.TextSize = was;
        Call("EnsureOptionHost");
        var options = Field<ExperimentalOptions>("ownOptions");
        foreach (bool on in new[] { true, false })
        {
            Settings.ScreenReader = on;
            options.ScreenReaderChanged();
            await Frames(3);
            Check(IsOpen && Win is { Lines.Count: > 0 }, $"a screen reader {(on ? "on" : "off")} leaves the open menu");
        }
        Menu.ClosePopup();
        await Seconds(0.4);
    }

    /// <summary>The option that brings the original windows.</summary>
    async Task Switch()
    {
        foreach (bool original in new[] { true, false })
        {
            Player();
            Settings.OriginalInventory = original;
            Call("ShowNativeParts");
            await Frames(3);
            Check(!IsOpen, "the open menu closes when the option changes");
            Player();
            await Seconds(0.8);
            Check(IsOpen && Canvas == null == original, "and the next one opens in the chosen form");
            await Shot("switched");
            await Signs(original);
        }
    }

    readonly System.Collections.Generic.Dictionary<string, double> movieSigns = new();
    /// <summary>The job's sign and the trophy's stand as far left of a name and a number as in the movie, whatever their length.
    /// Compared at the usual text size: the movie's letters do not grow.</summary>
    async Task Signs(bool original)
    {
        int size = Settings.TextSize;
        Settings.TextSize = 100;
        foreach (var (name, number) in new[] { ("Al", 7), ("Adventurer", 1234), (LongName, 1234567) })
        {
            Player(name, 500, number);
            await Away();
            await Seconds(0.8);
            var (at, (ink, near)) = (Corner(), await Drawn(Movie));
            await Shot("signs " + name);
            foreach (var (what, top, high) in new[] { ("job sign", 147.0, 14.0), ("trophy sign", 163.0, PlayerMenuWindow.ProfileHead - 163) })
            {
                double sign = ink($"{name} {what}", at.X + 3, at.Y + top, PlayerMenuWindow.Width - 6, high, 60).Position.X - at.X;
                GD.Print(FormattableString.Invariant($"   {(original ? "movie" : "own")} {name}: the {what} at {sign:0.0}"));
                if (original) movieSigns[name + what] = sign;
                else Same($"{name}: the {what} beside its text as in the movie", sign, movieSigns[name + what], near + 0.6);
            }
        }
        Settings.TextSize = size;
    }

    /// <summary>The menu's corner on its stage, in both forms.</summary>
    Vector2 Corner()
    {
        if (Win is { } w) return new((float)w.X, (float)w.Y);
        var b = ((AsDisplayObject)Menu.ShownList).GetBounds(null);
        return new((float)b.X, (float)b.Y);
    }
}
