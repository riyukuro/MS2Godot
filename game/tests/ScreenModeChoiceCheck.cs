using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Options;
using Ms2.Formats.World;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>Display check (res://tests/screen_mode_choice.tscn, args as <see cref="WindowDriver"/>, in a user folder and with an options file of
/// its own): the choice of the screen mode in the options' Graphics page and in the quick setup, with a stand-in for the engine's exclusive
/// full screen (<see cref="ExclusiveScreen"/>), which no other system has: offered and not, taken, refused, put back, and what the bug
/// report says of it. With --langs it only takes the pictures and checks that every line has its room.</summary>
public partial class ScreenModeChoiceCheck : Node
{
    public override void _Ready() => WindowDriver.Start(this, new ScreenModeChoiceDriver { Name = "ScreenModeChoiceDriver" }, "1280x720");
}

public partial class ScreenModeChoiceDriver : WindowDriver
{
    protected override string Title => "screen mode choice";

    static readonly string[] Radios = { GraphicOptionPage.ExclusiveScreenControl, "m_screenModeWindow", "m_screenModeFullWindow" };     // by the stored mode
    static readonly string[] Names = { ScreenModes.ExclusiveLabel, ScreenModes.WindowLabel, ScreenModes.BorderlessLabel };
    static readonly string[] Tips = { ScreenModes.ExclusiveTip, ScreenModes.WindowTip, ScreenModes.BorderlessTip };

    bool can = true, refuses, has;
    readonly List<bool> asked = new();
    GameOptionHost Host => Field<GameOptionHost>("optionHost");
    OptionWindow Window => Host?.Movie?.Native as OptionWindow;
    OptionControl Row(int mode) => Window.Rows.FirstOrDefault(c => c.Name == Radios[mode] && c.Shown);
    static int Stored => GameOptions.Current.GraphicOption.ScreenMode;

    void Stand() => ExclusiveScreen.Stand = (() => can, on => { asked.Add(on); has = on && can && !refuses; }, () => has);

    async Task<bool> OpenPage()
    {
        Settings.OriginalInventory = false;
        Call("OpenGameOption", 0);
        if (!await Until(() => Window != null && Host is { IsClosed: false })) { Check(false, "no options window"); return false; }
        await Frames(20);
        Host.ShowTab(Host.Movie.Dialog.MovieIndex(6));
        await Frames(4);
        if (Row(1) == null) { Check(false, "no screen modes on the page"); return false; }
        Window.Scroll.MoveTo((int)Math.Max(0, Row(1).Y - 150));
        await Frames(4);
        return true;
    }

    async Task ClosePage()
    {
        Host.Movie.Close();
        Check(await Until(() => Host is not { IsClosed: false } || Window == null), "the options close");
        await Seconds(0.4);
    }

    async Task Choose(int mode, bool keep)
    {
        asked.Clear();
        Check(Window.Form.Press(Row(mode)), $"mode {mode} can be pressed");
        Window.Form.Apply();
        if (!await Until(() => MessageBoxLayer.Instance?.Shown == true)) { Check(false, $"mode {mode}: no question whether to keep it"); return; }
        await Frames(10);
        MessageBoxLayer.Instance.Click(keep ? 0 : 1);
        Check(await Until(() => MessageBoxLayer.Instance?.Shown != true), "the question closes");
        await Frames(20);
    }

    void Is(int mode, string where)
    {
        Check(Stored == mode, $"{where}: mode {Stored} is stored, not {mode}");
        Check(ScreenMode.Current is { } r && ScreenModes.ModeOf(r) == mode, $"{where}: the window is {ScreenMode.Current}, not mode {mode}");
        Check(has == (mode == 0 && can && !refuses), $"{where}: the monitor is {(has ? "" : "not ")}taken");
        if (Window != null) for (int m = 0; m < 3; m++) if (Row(m) is { } row) Check(row.Selected == (m == mode), $"{where}: {Names[m]} is {(row.Selected ? "" : "not ")}marked");
    }

    protected override async Task Walk()
    {
        Stand();
        if (!await OpenPage()) return;
        int first = Stored;
        await Choose(0, keep: true);
        Is(0, "exclusive");
        Check(asked.SequenceEqual(new[] { true }), "it is asked for once: " + string.Join(", ", asked));
        Check(BugReportInfo.WindowModeName() == "exclusive full screen", "the bug report says " + BugReportInfo.WindowModeName());
        has = false;        // the driver took it away
        Check(BugReportInfo.WindowModeName().EndsWith(", exclusive chosen but not active"), "after a loss the bug report says " + BugReportInfo.WindowModeName());
        await Choose(2, keep: true);
        Is(2, "borderless");
        Check(asked.SequenceEqual(new[] { false }), "it is given back once: " + string.Join(", ", asked));
        Check(!BugReportInfo.WindowModeName().Contains("exclusive"), "borderless: the bug report says " + BugReportInfo.WindowModeName());
        const DisplayServer.WindowMode covers = DisplayServer.WindowMode.ExclusiveFullscreen;   // what the engine calls it on Windows
        Check(BugReportInfo.WindowModeName(covers, true, false, false) == "borderless full screen", "borderless on Windows: " + BugReportInfo.WindowModeName(covers, true, false, false));
        Check(BugReportInfo.WindowModeName(covers, true, false, true) == "borderless full screen, exclusive chosen but not active", "chosen on Windows: " + BugReportInfo.WindowModeName(covers, true, false, true));
        await Choose(0, keep: false);
        Is(2, "exclusive, not kept");
        refuses = true;
        await Choose(0, keep: true);
        Is(0, "refused");
        for (int i = 0; i < 4; i++) { ScreenMode.FollowScreen(); await Seconds(0.3); }
        Check(asked.Count == 1, $"a refusal is asked again {asked.Count - 1} times");
        refuses = false;
        await ClosePage();

        // the same options where the game cannot (another system, another engine): two choices, and the stored mode stays
        can = has = false;
        if (!await OpenPage()) return;
        Check(Row(0) == null, "the exclusive full screen is offered though the game cannot");
        Check(Row(2)?.Selected == true, "a stored full screen shows as the borderless one");
        Window.Form.Apply();
        await Frames(10);
        Check(Stored == 0 && MessageBoxLayer.Instance?.Shown != true, "Apply on an untouched page keeps the stored full screen");
        await Shot("options-two");
        await ClosePage();
        var q = QuickSetup.Open();
        await Frames(5);
        Check(q.Picked("Mode") == 1, "the quick setup shows it as the borderless one");
        await Shot("quick-setup-two");
        q.PressNext();
        await Frames(5);
        Check(q.Page == 1 && !q.AskingKeep && Stored == 0, "Next on an untouched page switches nothing");
        q.QueueFree();
        await Frames(5);

        can = true;
        q = QuickSetup.Open();
        await Frames(5);
        Check(q.Picked("Mode") == 2, "with it the quick setup shows it as itself");
        q.Pick("Mode", 1);
        asked.Clear();
        q.PressNext();
        await Frames(10);
        Check(q.AskingKeep && Stored == 2 && !has && asked.SequenceEqual(new[] { false }), "the quick setup gives the monitor back");
        q.RevertDisplay();
        await Frames(10);
        Is(0, "the quick setup's change put back");
        q.QueueFree();
        await NotThrough();
        ScreenMode.PutBack(first, 0, 1280, 720);
        await Looks();
    }

    static string[] Marks => System.IO.Directory.GetFiles(ProjectSettings.GlobalizePath("user://"), ExclusiveScreenMark.Prefix + "*");

    /// <summary>A start or a change with the exclusive full screen that did not get through: the mark that says so, and the start after it.</summary>
    async Task NotThrough()
    {
        Check(Marks.Length == 1, "the change is marked: " + Marks.Length);
        ExclusiveScreen.End();
        Check(Marks.Length == 0, "a normal end leaves no mark");
        has = false;
        ScreenMode.ApplyAtStartup();
        Is(0, "the start after a normal end");
        Check(Marks.Length == 1 && ExclusiveScreen.TellIfGivenUp() == null, "that start is marked, and says nothing");
        double from = Time.GetTicksMsec();
        Check(await Until(() => Marks.Length == 0, 30), "the mark goes when the game has drawn on");
        Check(Time.GetTicksMsec() - from > 15000, $"it goes after {Time.GetTicksMsec() - from} ms");
        ExclusiveScreen.Changes(taken: false);
        Check(Marks.Length == 1, "the focus goes: marked again");
        ExclusiveScreen.End();

        // the mark of a run that is gone
        string left = System.IO.Path.Combine(ProjectSettings.GlobalizePath("user://"), ExclusiveScreenMark.Prefix + "999999999" + ExclusiveScreenMark.Extension);
        System.IO.File.WriteAllText(left, "5 5");
        asked.Clear();
        has = false;
        ScreenMode.ApplyAtStartup();
        Is(2, "the start after one that did not get through");
        Check(asked.All(on => !on) && Marks.Length == 0, "it does not ask for the monitor");
        var box = ExclusiveScreen.TellIfGivenUp();
        Check(box != null && await Until(() => MessageBoxLayer.Instance?.Shown == true), "it says so");
        await Seconds(0.4);
        await Shot("given-up");
        MessageBoxLayer.Instance.Click(0);
        Check(await Until(() => MessageBoxLayer.Instance?.Shown != true) && ExclusiveScreen.TellIfGivenUp() == null, "once");

        // a mark beside another mode, and a game that cannot have the exclusive one
        System.IO.File.WriteAllText(left, "5 5");
        ScreenMode.ApplyAtStartup();
        Check(Stored == 2 && Marks.Length == 0 && ExclusiveScreen.TellIfGivenUp() == null, "beside another mode a mark goes without a word");
        ExclusiveScreen.Stand = null;
        GameOptions.Current.GraphicOption.ScreenMode = 0;
        System.IO.File.WriteAllText(left, "5 5");
        ScreenMode.ApplyAtStartup();
        Check(Stored == 0 && ExclusiveScreen.TellIfGivenUp() == null, "another system keeps the stored mode and says nothing");
        System.IO.File.Delete(left);
        Check(Marks.Length == 0, "and marks nothing");
        Stand();
    }

    /// <summary>The three choices in both places, every word with the room it needs.</summary>
    protected override async Task Looks()
    {
        Stand();
        can = true;
        if (!await OpenPage()) return;
        var shownNames = new List<string>();
        for (int mode = 0; mode < 3; mode++)
        {
            var row = Row(mode);
            string name = Window.Form.Read(row.Label);
            shownNames.Add(name);
            Check(name == OwnWords.Of(Names[mode]) && !name.StartsWith('$'), $"mode {mode} is called '{name}'");
            Check(Window.Form.Read(row.Tip) == OwnWords.Of(Tips[mode]), $"mode {mode} says '{Window.Form.Read(row.Tip)}'");
        }
        Check(shownNames.Distinct().Count() == 3, "two modes have one name");
        foreach (int mode in new[] { 1, 2, 0 })
        {
            var box = Window.BoxOf(Row(mode));
            await Move(At(View, box.X + 60, box.Y + box.Height / 2));
            await Seconds(0.8);
            await Shot("options-" + mode);
        }
        await Away();
        await ClosePage();

        var q = QuickSetup.Open();
        await Frames(5);
        for (int i = 0; i < 3; i++)
        {
            q.Pick("Mode", i);
            await Frames(3);
            foreach (var l in q.FindChildren("*", nameof(Label), true, false).OfType<Label>())     // perf-ok: once, in a check
                if (l.IsVisibleInTree() && l.GetVisibleLineCount() < l.GetLineCount()) Check(false, $"quick setup: '{l.Text}' is cut");
            var choice = (OptionButton)q.FindChild("Mode", true, false);
            Check(choice.GetItemText(i) == new[] { shownNames[1], shownNames[2], shownNames[0] }[i], $"quick setup: choice {i} is called '{choice.GetItemText(i)}'");
            Check(choice.GetMinimumSize().X <= choice.Size.X + .5f, $"quick setup: '{choice.Text}' needs {choice.GetMinimumSize().X}, has {choice.Size.X}");
            var screen = GetViewport().GetVisibleRect();
            var panel = ((Control)q.FindChild("Title", true, false)).GetParent<Control>().GetGlobalRect();
            Check(screen.Encloses(panel), $"quick setup: {panel} is larger than the screen {screen}");
            await Shot("quick-setup-" + i);
        }
        q.QueueFree();
        await Frames(5);
        ExclusiveScreen.Stand = null;
    }

    MovieDialog View => Field<OptionView>("optionView")?.Movie;
}
