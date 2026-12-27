using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>Display check (res://tests/game_menu.tscn, args as <see cref="WindowDriver"/>): the menu in the corner of a HudScene without
/// a session, ours and the original in the same states (<c>--window-ui=classic</c>).</summary>
public partial class GameMenuCheck : Node
{
    public override void _Ready() => WindowDriver.Start(this, new GameMenuDriver { Name = "GameMenuDriver" }, "1280x720");
}

public partial class GameMenuDriver : WindowDriver
{
    protected override string Title => "game menu";
    readonly List<string> asked = new();
    GameMenuController Menu => Field<GameMenuController>("gameMenu");
    MovieDialog Movie => Field<MovieDialog>("gameMenuMovie");
    GameMenuWindow Win => (Menu.Native as GameMenuHost)?.Menu;
    IGameMenuView View => (IGameMenuView)Menu.Native ?? new GameMenuMovie(Menu.Host);
    GameMenuCanvas Canvas => Movie?.View?.Native as GameMenuCanvas;

    /// <summary>The top entries as the last build listed them, each with its rows, the lowest first.</summary>
    List<(GameMenuItem Item, string Name, List<string> Rows)> Entries() => Menu.Table.TopItems().Where(i => Menu.Listed.Contains(i.Id))
        .Select(i => (i, NameOf(i.Id), i.Children.Where(c => Menu.Listed.Contains(c.Id)).Select(c => NameOf(c.Id)).ToList())).ToList();
    string NameOf(int id) => (string)typeof(GameMenuController).GetMethod("MenuName", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(Menu, new object[] { id });

    /// <summary>The middle of an entry's picture: the same in the movie.</summary>
    Vector2 Icon(GameMenuItem i) => At(Movie, GameMenuWindow.MenusX + i.Col * GameMenuWindow.ColumnStep + 25,
        GameMenuWindow.MenusY + GameMenuWindow.BottomRowY - i.Row * GameMenuWindow.RowStep + 28);

    /// <summary>The middle of an open list's row, counted from below.</summary>
    Vector2 Row(GameMenuItem i, int row) => Icon(i) + At(Movie, 0, -(28 + GameMenuWindow.ListGap + GameMenuWindow.ListRim + (row + 0.5) * GameMenuWindow.ListRow)) - At(Movie, 0, 0);

    async Task Held(Vector2 at, string name)
    {
        Input.ParseInputEvent(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = true, ButtonMask = MouseButtonMask.Left });
        await Seconds(0.4);
        await Shot(name);
        await Away();
        Input.ParseInputEvent(new InputEventMouseButton { Position = new(5, 5), GlobalPosition = new(5, 5), ButtonIndex = MouseButton.Left });
        await Seconds(0.3);
    }

    /// <summary>Every entry in the enabled state, without a mark.</summary>
    /// <summary>Whether a line of the text ends inside a word.</summary>
    static bool BreaksAWord(RichText block, string text)
    {
        int at = 0;
        foreach (string word in Ms2.Avm2.Flash.WordWrapRules.Unbreakable(text))
        {
            int from = block.Text.IndexOf(word, at, StringComparison.Ordinal);
            if (from < 0) return true;
            at = from + word.Length;
            foreach (var line in block.Lines) if (line.From > from && line.From < at) return true;
        }
        return false;
    }

    void Fresh() { Menu.RefreshMenu(); View.SetPetInfo(false, 0, 0); View.SetQuest(false, false); }

    protected override async Task Walk()
    {
        bool native = !Settings.OriginalInventory;
        Check(Menu.Native != null == native, "the menu is the chosen one");
        Menu.MenuAction += def => asked.Add(def.Name);
        await Cost(Menu.RefreshMenu, () => { });
        var entries = Entries();
        GD.Print("   entries: " + string.Join("; ", entries.Select(e => $"{e.Name} {e.Item.Row},{e.Item.Col} [{string.Join(" ", e.Rows)}]")));
        var groups = entries.Where(e => e.Rows.Count > 0).ToList();
        var plain = entries.First(e => e.Rows.Count == 0);
        Fresh();
        await Away();
        await Seconds(1.5);                                                // the character's picture
        await Shot("rest");
        View.SetPetInfo(true, 1, 0);
        View.SetQuest(true, true);
        await Seconds(0.5);
        await Shot("pet and quest");
        await Move(At(Movie, GameMenuWindow.Quest.X + 20, GameMenuWindow.Quest.Y + 25));
        await Seconds(0.7);
        await Shot("quest marked");
        View.SetPetInfo(true, 1, 1);
        await Move(At(Movie, GameMenuWindow.PetInfo.X + 10, GameMenuWindow.PetInfo.Y + 12));
        await Seconds(0.7);
        await Shot("pet marked");
        await Move(At(Movie, GameMenuWindow.Camera.X + 13, GameMenuWindow.Camera.Y + 15));
        await Seconds(0.7);
        await Shot("camera marked");
        View.SetPetInfo(false, 0, 0);
        View.SetQuest(false, false);
        float grownRows = 1;
        foreach (var e in groups)
        {
            await Move(Icon(e.Item));
            await Seconds(0.7);
            await Shot("list " + e.Name);
            if (native && Settings.TextSize > 100) GD.Print($"   {e.Name}: rows written at {Canvas.RowGrown * 100:0} %");
            if (native && Settings.TextSize > 100) grownRows = Math.Max(grownRows, Canvas.RowGrown);
        }
        if (native && Settings.TextSize > 100) Check(grownRows > 1, "a list's texts grow with the text size option");
        var g = groups.MaxBy(e => e.Rows.Count);
        await Move(Icon(g.Item));
        await Seconds(0.4);
        await Move(Row(g.Item, 1));
        await Seconds(0.6);
        await Shot("row marked");
        await Held(Row(g.Item, 1), "row held");
        Check(asked.Count == 0, "a row let go beside it asks nothing: " + string.Join(", ", asked));
        await Move(Icon(plain.Item));
        await Seconds(0.7);
        await Shot("entry marked");
        await Held(Icon(plain.Item), "entry held");
        Check(asked.Count == 0, "an entry let go beside it asks nothing: " + string.Join(", ", asked));

        // every mark, on an entry, a group and its rows
        View.Button(plain.Name).SetNotifyCount(plain.Name, 7);
        for (int i = 0; i < groups.Count; i++)
        {
            var b = View.Button(groups[i].Name);
            string row = groups[i].Rows[0], next = groups[i].Rows[^1];
            if (i == 0) { b.SetNotifyCount(row, 3); b.SetNotifyUp(next, true); }
            if (i == 1) { b.SetNotifyNew(next, true); b.SetNotifyCount(row, 128); }
            if (i == 2) { b.SetNotifyRedCircle(next, true); b.SetEventPopup(row, "Event"); }
            if (i == 3) b.SetEventPopup(next, "A longer word about an event");
        }
        await Away();
        await Seconds(0.8);
        await Shot("signs");
        for (int i = 0; i < Math.Min(4, groups.Count); i++)
        {
            await Move(Icon(groups[i].Item));
            await Seconds(0.7);
            await Shot("signs " + groups[i].Name);
        }
        Fresh();
        View.Button(plain.Name).SetMenuEnable(plain.Name, false);
        View.Button(g.Name).SetMenuEnable(g.Rows[1], false);
        View.Button(groups[0].Name).SetMenuEnable(groups[0].Name, false);
        View.Button(groups[1].Name).SetFocused(true);
        await Move(Icon(g.Item));
        await Seconds(0.7);
        await Shot("off");
        await Away();
        Fresh();
        if (!native) return;
        // the names under the entries, which the global data shows on phones only: in this language every word has its line
        Settings.MenuButtonLabels = true;
        Menu.RefreshMenu();
        await Seconds(0.4);
        Check(Win.Entries.All(e => e.Caption.Length > 0), "every entry has its name under it: " + string.Join(", ", Win.Entries.Select(e => e.Caption)));
        foreach (var e in Win.Entries)
        {
            var block = Canvas.CaptionBlock(e.Caption);
            Check(block.Width <= 56 && !BreaksAWord(block, e.Caption), $"no word of the name is broken: {e.Caption}, {block.Count} lines of {block.LineHeight:0.#}, {block.Width:0.#} wide");
        }
        await Shot("names");
        Settings.MenuButtonLabels = null;
        Menu.RefreshMenu();
        Fresh();
        await Seconds(1);
        await Rests((Node)Movie.View.Native, () => ((IDrawn)Win).Dirty);
        await Click(Icon(plain.Item));
        await Seconds(0.3);
        Check(asked.Count == 1, "one click asks once: " + string.Join(", ", asked));
        asked.Clear();
        await OpenList(g.Item);
        Settings.OriginalInventory = true;
        Call("ShowNativeParts");
        await Seconds(1);
        Check(Menu.Native == null && Movie.View.Native == null, "the option brings the original menu at once");
        Check(Entries().Count == entries.Count, "with the same entries");
        await Shot("original");
        Settings.OriginalInventory = false;
        Call("ShowNativeParts");
        await Seconds(0.5);
        Check(Win is { Entries.Count: > 0 } && Win.Entries.Count == entries.Count, "and ours is back with its entries");
        Settings.ScreenReader = true;
        Call("ShowGameMenu");
        await Seconds(0.5);
        Check(Menu.Native == null, "a screen reader gets the original menu, whose texts it can read");
        Settings.ScreenReader = false;
        Call("ShowGameMenu");
        await Seconds(0.5);
        void Reader(bool on) { Settings.ScreenReader = on; Call("ShowGameMenu"); }
        GD.Print("   the whole menu made, the original's and then ours:");
        await Cost(() => Reader(true), () => Reader(false), 3);
        Reader(true);
        await Cost(() => Reader(false), () => Reader(true), 3);
        Reader(false);
        await Seconds(0.5);
        await Shot("back");
    }

    /// <summary>The options change while a list is open: the text size, a screen reader and "Original windows", the last two by what the
    /// option window runs.</summary>
    async Task OpenList(GameMenuItem group)
    {
        async Task Open(string when)
        {
            await Away();
            await Seconds(0.3);
            await Move(Icon(group));
            await Seconds(0.6);
            Check(Win?.Open != null, "a list is open " + when);
        }
        await Open("with the usual letters");
        int was = Settings.TextSize;
        foreach (int size in new[] { 150, was })
        {
            Settings.TextSize = size;
            await Seconds(0.3);
            Check(Win.Open != null && Canvas.RowGrown > 1 == size > 100, $"the open list's rows are written at {size} %: {Canvas.RowGrown:0.00}");
            await Shot($"list open, text {size}");
        }
        Call("EnsureOptionHost");
        var options = Field<ExperimentalOptions>("ownOptions");
        foreach (var (what, turn) in new (string, Action<bool>)[]
                 { ("a screen reader", on => { Settings.ScreenReader = on; options.ScreenReaderChanged(); }), ("the original windows", on => { Settings.OriginalInventory = on; options.OriginalWindowsChanged(); }) })
        {
            await Open("before " + what);
            turn(true);
            await Seconds(0.4);
            Check(Menu.Native == null && Movie.View.Native == null, what + ": the original menu takes over from an open list");
            await Away();
            await Move(Icon(group));
            await Seconds(0.6);
            await Shot("list of the original with " + what);
            turn(false);
            await Seconds(0.4);
            Check(Win is { Open: null } or { Open.Rows.Count: > 0 }, what + " off: ours is back");
            await Open("after " + what);
            // most rows open their window, by its number
            var def = Menu.Table.FindByName(Win.Open.Rows[1].Name);
            void Window(int id) => asked.Add("window " + id);
            Menu.ToggleDialog += Window;
            asked.Clear();
            await Click(Row(group, 1));
            await Seconds(0.3);
            Menu.ToggleDialog -= Window;
            Check(asked.SequenceEqual([def.Action != null ? def.Name : "window " + def.UiId]) && Win.Open == null,
                $"the row {def.Name} picked after {what} asks once and closes the list: {string.Join(", ", asked)}");
            Menu.OnCallback(def.Name, []);   // its window goes again
            asked.Clear();
        }
        await Away();
        await Seconds(0.3);
    }
}
