using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>The build mode's list of pieces, for the owner and for a helper.</summary>
sealed class PaletteCase : HouseCase
{
    public override string MovieField => "cubePaletteMovie";
    public override string ControllerField => "cubePalette";
    public override bool EscapeCloses => false;
    public override float PastRight => 4;
    /// <summary>The movie has nothing between its two checks, so a long label of the first one runs on there. Here undo and redo stand
    /// in that gap and the label is made to end before them.</summary>
    public override Rect2? Unlike => new((float)CubePaletteWindow.UsableX, (float)CubePaletteWindow.StepY, (float)(CubePaletteWindow.RedoX + CubePaletteWindow.StepWidth - CubePaletteWindow.UsableX), (float)CubePaletteWindow.StepHigh);
    UgcCubePaletteDialogController C => (UgcCubePaletteDialogController)D.Controller;
    bool helps;

    public override void Prepare()
    {
        base.Prepare();
        House.CanBuild();
    }

    public override void Open()
    {
        Owner(true);
        Give(Session.Housing, "<OwnerId>k__BackingField", helps ? Other : 0L);
        // the build mode of another window's walk has it open, in the form of that time
        if (D.Controller is { IsClosed: false } open) open.CloseAtOnce();
        Session.CubeCraft.Set(1, 0, null, false);
        D.Call("TickCubePalette", 0.0);
        var c = C;
        c.Send = D.Sent.Add;
        // the build mode opens it again every frame: closed by the check it stays closed. Told after the call, as the option
        // closes it only to open it in the other form at once
        var house = Session;
        c.Unloaded += () => Callable.From(() => { if (Session == house && (D.Controller == null || D.Controller == c)) house.CubeCraft.Set(0, 0, null, false); }).CallDeferred();
    }

    /// <summary>What the server answers to the cube that was asked for.</summary>
    async Task Answer()
    {
        for (int i = 0; i < 300 && C.FocusActive; i++) await D.Frames(1);
        await D.Frames(4);
        int row = C.Native != null ? C.ShownRow : (int)Ms2.Avm2.Rt.ToInt32(C.Host.Get(C.Host.Child("m_cubeList"), "selectedIndex"));
        House.Answer(C.Holder, row);
        await D.Seconds(0.6);
    }

    /// <summary>The two buttons of the original's gap: grey with nothing to take back, and each asks for its own step, once for a click.</summary>
    async Task UndoAndRedo()
    {
        const double undo = CubePaletteWindow.UndoX + CubePaletteWindow.StepWidth / 2, redo = CubePaletteWindow.RedoX + CubePaletteWindow.StepWidth / 2, y = CubePaletteWindow.StepY + CubePaletteWindow.StepHigh / 2;
        var c = C;
        var was = (c.CanUndoStep, c.CanRedoStep, c.UndoStep, c.RedoStep);
        int back = 0, again = 0;
        bool can = false;
        (c.CanUndoStep, c.CanRedoStep, c.UndoStep, c.RedoStep) = (() => can, () => can, () => back++, () => again++);
        async Task Click(int undone, int redone, string what)
        {
            (back, again) = (0, 0);
            await D.On(undo, y, true);
            await D.On(redo, y, true);
            D.Check((back, again) == (undone, redone), $"undo and redo {what}: {back} and {again} steps, {undone} and {redone} expected");
        }
        c.Native.StepsChanged();
        await Click(0, 0, "with nothing to take back");
        await D.Look("steps-none");
        can = true;
        c.Native.StepsChanged();
        await D.Look("steps");
        await D.On(undo, y);
        await D.Look("undo-over", aside: false);
        await D.On(redo, y);
        await D.Look("redo-over", aside: false);
        await Click(1, 1, "clicked once each");
        (c.CanUndoStep, c.CanRedoStep, c.UndoStep, c.RedoStep) = was;
        c.Native.StepsChanged();
        await D.Aside();
    }

    void Own(int row, int count) => House.Stock(C.Holder, row, count);

    async Task Step(string name, bool aside = true) { await Answer(); await D.Look(name, aside: aside); }

    /// <summary>What a frame of a rolling list costs, down and back up: new pieces and pieces it has shown.</summary>
    async Task Rolling()
    {
        foreach (bool down in new[] { true, false })
        {
            var bytes = new long[60];
            var ms = new double[60];
            for (int i = 0; i < bytes.Length; i++)
            {
                long had = System.GC.GetAllocatedBytesForCurrentThread();
                var w = System.Diagnostics.Stopwatch.StartNew();
                await D.Roll(down);
                ms[i] = w.Elapsed.TotalMilliseconds;
                bytes[i] = System.GC.GetAllocatedBytesForCurrentThread() - had;
            }
            System.Array.Sort(bytes);
            System.Array.Sort(ms);
            GD.Print(System.FormattableString.Invariant($"   three frames with a row {(down ? "down" : "back up")}: {bytes[30] / 1024.0:0.0} KB (most {bytes[^1] / 1024} KB), {ms[30]:0.0} ms (longest {ms[^1]:0.0} ms)"));
        }
        await D.Frames(4);
    }

    public override async Task Pictures()
    {
        // what the walk of the other form left in the stock
        Own(0, 0); Own(2, 0);
        C.RefreshCubeList(true);
        await D.Aside();
        await Step("first");
        if (C.Native != null) await UndoAndRedo();
        if (!D.WalksAlong) return;
        await D.On(420, 90);
        await D.Look("over-piece", aside: false);
        await D.On(420, 90, true);
        await Step("chosen");
        await D.On(420, 190, true);
        await Step("second-row");
        await D.On(420, 90);
        for (int i = 0; i < 3; i++) await D.Roll(true);
        await D.Look("wheel");
        await Rolling();
        await D.On(1260, 220);
        await D.Look("over-down", aside: false);
        await D.On(60, 45);
        await D.Look("over-type", aside: false);
        for (int i = 0; i < 6; i++)
        {
            await D.On(60, 24 + i * 26.5, true);
            await Step("type" + i);
        }
        await D.On(60, 24, true);
        await Answer();
        foreach (var (name, x) in new[] { ("main", 230.0), ("sub", 390.0), ("order", 540.0) })
        {
            await D.On(x, 24);
            await D.Look(name + "-over", aside: false);
            await D.On(x, 24, true);
            await D.Seconds(0.5);
            await D.Look(name + "-open");
            await D.On(x, -35);
            await D.Look(name + "-choice", aside: false);
            await D.On(x, -35, true);
            await Step(name + "-chosen");
        }
        await D.On(640, 26, true);
        await Step("usable");
        await D.On(640, 26, true);
        await Answer();
        await D.On(863, 26, true);
        await Step("owned-none");
        await D.On(863, 26, true);
        await Answer();
        Own(0, 3); Own(2, 12);
        await D.On(355, 90, true);
        await Step("owned-piece");
        await D.On(1100, 24, true);
        await D.Look("search-focus", aside: false);
        await D.Type("wood");
        await D.Look("search-typed", aside: false);
        await D.On(1267, 24, true);
        await Step("search");
        await D.On(1267, 24);
        await D.Look("over-search", aside: false);
        await D.On(450, 90, true);
        await Answer();
        C.Ctx.SalePrice = r => r.Price / 2;
        C.Ctx.CubeLocked = id => id % 3 == 0;
        C.RefreshCubeList(true);
        await Step("sale-locked");
        await Tips((228, 100), (355, 90), (450, 90), (60, 24), (230, 24), (640, 26), (863, 26), (1267, 24), (282, 220));
        await Calls(null, async now =>
        {
            foreach (var (name, x, y) in new[] { ("the preview's picture", 228.0, 100.0), ("its name", 228.0, 180.0), ("its cross", 283.0, 220.0), ("a piece", 355.0, 90.0), ("a type", 60.0, 24.0) })
            {
                now(name); await D.On(x, y, true); await D.Seconds(0.6);
                now(name + " twice"); await D.On(x, y, true); await D.On(x, y, true); await D.Seconds(0.6);
                now(name + " right"); await D.RightPress(); await D.Seconds(0.3);
            }
            now("pulled"); await D.Pull(605, 26, -60, -60);
            now("pulled at the preview"); await D.Pull(228, 180, 30, 30);
        });
        await D.Look("pulled");
        D.Controller.CloseAtOnce();
        helps = true;
        Open();
        await Step("helper");
        helps = false;
    }
}
