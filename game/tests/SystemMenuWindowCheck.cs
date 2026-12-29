using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>Display check (res://tests/system_menu_window.tscn, args as <see cref="WindowDriver"/>): the Esc menu of a HudScene without a
/// session, with and without a way out of the field, its channels, the option that brings the original window, and what opening costs.</summary>
public partial class SystemMenuWindowCheck : Node
{
    public override void _Ready() => WindowDriver.Start(this, new SystemMenuDriver { Name = "SystemMenuDriver" }, "1280x720");
}

public partial class SystemMenuDriver : WindowDriver
{
    protected override string Title => "system menu";
    readonly List<string> asked = new();
    MovieDialog Movie => Field<MovieDialog>("systemMenuMovie");
    SystemMenuController Menu => Field<SystemMenuController>("systemMenu");
    SystemMenuWindow Window => Menu.Native as SystemMenuWindow;

    void Open(bool leave = false, int channels = 14)
    {
        MapType(leave);
        Call("OpenSystemMenu");
        Fill(Menu, asked, channels);
    }

    /// <summary>A field with channels, answered by the check; the way out of it named by <paramref name="leaveText"/>.</summary>
    public static void Fill(SystemMenuController c, List<string> asked, int channels, string leaveText = null)
    {
        asked.Clear();
        if (leaveText != null) c.Native?.Show(leaveText, false);
        (c.ChannelGroupName, c.CurrentChannel) = ("", 2);
        c.Channels = Enumerable.Range(1, channels).Select(i => new ChannelRow(i)).ToArray();
        c.ChangeChannel = id => { asked.Add("channel " + id); return true; };
        c.Notify();
    }

    Vector2 Line(SystemMenuEntry e) => At(Movie, Window.EntryBox(Window.Entries.ToList().IndexOf(e)));
    Vector2 Row(int row) => At(Movie, Window.List.X + 40, Window.List.Y + 1 + (row - Window.Scroll.First + 0.5) * SystemMenuWindow.RowHeight);
    Vector2 Place(string name, int row = -1) => (Vector2)Call("SystemMenuPoint", name, row);

    protected override async Task Walk()
    {
        bool native = !Settings.OriginalInventory;
        await Middle(native);
        await Cost(() => Open(), () => Menu.CloseAtOnce());
        await LeavesNothing("Esc menu", () => { Open(); return Menu; }, () => Menu.Close());
        Open();
        Check(Menu.Native != null == native, "the window is the chosen one");
        await Seconds(0.8);
        await Away();
        await Shot("open");
        await Move(Place("m_graphic"));
        await Seconds(0.4);
        await Shot("marked");
        await Click(Place("m_selectChannel"));
        await Seconds(0.5);
        await Shot("box");
        await Move(Place("m_channel"));
        await Seconds(0.5);
        await Shot("box marked");
        await Click(Place("m_channel"));
        await Seconds(0.5);
        await Shot("list");
        var on = Place("m_channel");
        await Move(on + new Vector2(0, 100));
        await Seconds(0.5);
        await Shot("row marked");
        await Click(on + new Vector2(0, 100), 12, MouseButton.WheelDown);
        await Seconds(0.5);
        await Shot("list end");
        await Click(on + new Vector2(0, 100), 12, MouseButton.WheelUp);
        await Seconds(0.3);
        await Click(native ? Place("m_channel", 4) : At(Movie, 133, 247));
        await Seconds(0.6);
        Check(asked.SequenceEqual(new[] { "channel 5" }), "one channel is asked for: " + string.Join("; ", asked));
        await Shot("picked");
        Menu.CloseAtOnce();
        Open(true, 4);
        await Seconds(0.8);
        await Away();
        await Shot("leave");
        await Click(Place("m_exitGame"), 2);
        await Seconds(0.8);
        Check(MessageBoxQueue.Current() != null && Menu == null, "the way out of the game asks first, a double click too, and the menu is gone");
        await Shot("exit");
        await Press(Key.Escape);
        await Seconds(0.5);
        Check(MessageBoxQueue.IsIdle, "one box, and Escape is no");
        if (!native) return;
        Open(true, 4);
        await Seconds(0.8);
        await Align();
        await Mouse();
        await Rests((Node)Movie.View.Native, () => ((IDrawn)Window).Dirty);
        await Switch();
        for (int i = 0; i < 3; i++)
        {
            Menu.CloseAtOnce();
            Open();
            Check(Window != null, "closed and opened in one frame it is ours still");
        }
        await Seconds(0.5);
        await Click(Line(SystemMenuEntry.Resume));
        Check(await Until(() => Menu == null), "the last line closes it");
    }

    /// <summary>The menu's middle is the window's at every size, also when it was opened, or is open, while the window had another one.
    /// The original counts its hidden first line too: its shorter menu is told, not checked.</summary>
    async Task Middle(bool native)
    {
        CharacterFolder.Shot = new CharacterFolder(1, 1);      // places are stored, and read by the next menu
        var own = ScreenMode.PixelSize(GetWindow());
        void Where(string how, bool leave)
        {
            var win = ScreenMode.PixelSize(GetWindow());
            double height = native ? Window.Height : leave ? SystemMenuWindow.WholeHeight : SystemMenuWindow.WholeHeight - SystemMenuWindow.Pitch;
            var off = At(Movie, SystemMenuWindow.Width / 2, height / 2) - win / 2;
            GD.Print($"   middle: {win.X}x{win.Y} {(leave ? "7 lines" : "6 lines")}, {how}: {off.X:0.#},{off.Y:0.#} beside the window's");
            if (native || leave) Check(Math.Abs(off.X) <= 1.5 && Math.Abs(off.Y) <= 1.5, $"{how} at {win.X}x{win.Y} the menu is {off} beside the middle");
        }
        foreach (bool leave in new[] { false, true })
        {
            foreach (var size in new[] { new Vector2I(1024, 768), new Vector2I(1440, 900), new Vector2I((int)own.X, (int)own.Y) })
            {
                if (size.X > own.X || size.Y > own.Y) continue;
                if (Menu == null) Open(leave);
                await Seconds(0.6);
                ScreenMode.ApplyRequest(new Ms2.Formats.Options.WindowRequest(false, false, size.X, size.Y));
                Check(await Until(() => ScreenMode.PixelSize(GetWindow()) is var now && (int)now.X == size.X && (int)now.Y == size.Y), $"the window did not become {size}");
                await Seconds(0.8);
                Where("open through the change", leave);
                Menu.Close();
                await Until(() => Menu == null);
                await Seconds(0.3);
                Open(leave);
                await Seconds(0.8);
                await Away();
                Where("opened again", leave);
                await Shot(leave ? "middle leave" : "middle");
            }
            Menu.CloseAtOnce();
        }
        CharacterFolder.Shot = null;
    }

    protected override async Task Looks()
    {
        Open(true);
        await Seconds(0.8);
        await Click(Line(SystemMenuEntry.Channel));
        await Click(At(Movie, Window.ChannelBox));
        await Seconds(0.4);
        await Shot("list");
        hud.Escape();
        hud.Escape();
        await Away();
        await Seconds(0.4);
        await Shot("lines");
        await Align();
        Menu.CloseAtOnce();
    }

    async Task Mouse()
    {
        await Click(Line(SystemMenuEntry.Channel));
        await Click(At(Movie, Window.ChannelBox));
        Check(Window.ListOpen && Window.RowsShown == 4 && !Window.HasBar, "four channels need no bar");
        await Seconds(0.4);
        await Shot("short-list");
        Settings.StreamerMode = true;
        await Seconds(0.4);
        await Shot("streamer");
        Settings.StreamerMode = false;
        await Seconds(0.4);
        hud.Escape();
        Check(!Window.ListOpen && Window.BoxOpen, "Escape closes the list");
        hud.Escape();
        Check(!Window.BoxOpen && Menu != null, "then the choice");
    }

    async Task Switch()
    {
        foreach (bool original in new[] { true, false })
        {
            Settings.OriginalInventory = original;
            Call("ShowNativeParts");
            await Seconds(1);
            Check(Menu != null && Menu.Native == null == original, "the option changes the open menu at once");
            await Shot("switched");
        }
        Check(Window.Entries.Count == 7 && Window.Channels.Count == 4, "with all its lines");
        foreach (bool reader in new[] { true, false })
        {
            Settings.ScreenReader = reader;
            Call("ShowNativeParts");
            await Seconds(0.5);
            Check(Menu != null && Menu.Native == null == reader, "the screen reader reads the movie");
        }
        // the next menu opens while the one that got another drawing still goes
        var going = Movie;
        Menu.Close();
        Call("OpenSystemMenu");
        Check(Movie != going, "the menu opens again at once");
        await Seconds(1);
        Check(!IsInstanceValid(going) && Movie.GetParent().GetChildCount() == 1, "the menu that went left its drawing");
        Fill(Menu, asked, 4);
    }

    async Task Align()
    {
        int before = Fails;
        var (ink, near) = await Drawn(Movie);
        for (int i = 0; i < Window.Entries.Count; i++)
        {
            var (x, y, w, h) = Window.EntryBox(i);
            var b = ink(Window.Entries[i].ToString(), x + 12, y + 8, w - 24, h - 16, 60);
            Same(Window.Entries[i] + ", middle", b.GetCenter().X, x + w / 2, near + 1);
            Same(Window.Entries[i] + ", line", b.GetCenter().Y, y + h / 2, near + 2.5);
            Check(b.Position.X >= x + 13 && b.End.X <= x + w - 13, $"{Window.Entries[i]} is wider than its line");
        }
        GD.Print($"   align: {Fails - before} faults");
    }
}
