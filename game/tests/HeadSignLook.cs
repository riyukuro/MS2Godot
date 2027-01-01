using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// The comparison of signs over the heads drawn by the engine with the original movie's (<see cref="HeadSigns"/>), at several
/// window sizes. Both forms show the same signs in one run, and their pictures are compared. At rest nothing is painted again,
/// and switching there and back leaves the same picture.
/// Arguments: --out &lt;dir&gt; saves original, engine and difference (four times as strong) one above the other;
/// --sizes=1280x720,1920x1080; --allow &lt;pixels&gt; per picture (default 60); --only &lt;text&gt; for the pages with this in the name.
/// --hdr: under the linear 2D of an HDR display. --scale 200: with that interface size, in percent.
/// </summary>
public abstract partial class HeadSignLook : Node
{
    readonly List<string> fails = new();
    /// <summary>The layer of the signs, as the field's layers stand.</summary>
    protected CanvasLayer Layer { get; private set; }

    protected abstract string Title { get; }
    /// <summary>Makes the signs' holder on <see cref="Layer"/>. The original way is on.</summary>
    protected abstract void Open();
    /// <summary>The window has another scale.</summary>
    protected abstract void Rescale(float u);
    /// <summary>The scale of the window under test: where the entries of a page stand is reckoned with it.</summary>
    protected float Unit { get; private set; }
    /// <summary>The pages: a name, how many entries, and what puts the entries from one on and names the first left over.</summary>
    protected abstract IEnumerable<(string, int, Func<int, float, int>)> Pages(Vector2 stage);
    /// <summary>Takes the page's signs away.</summary>
    protected abstract void Clear();
    protected abstract int Shown { get; }
    protected abstract int Paints { get; }
    /// <summary>Whether a sign still stands as a clip.</summary>
    protected abstract bool AnyClip { get; }
    protected abstract string Gap { get; }
    /// <summary>After the original way was put up.</summary>
    protected virtual Task Original() => Task.CompletedTask;
    /// <summary>Whether the pictures must be the same.</summary>
    protected virtual bool Judged => true;
    /// <summary>Whether level lines one pixel high count apart, as upright ones do.</summary>
    protected virtual bool Rows => false;

    /// <summary>Whether everything the signs show is made: some of it is made on a worker.</summary>
    protected virtual bool Settled => true;

    /// <summary>What else is to be looked at, with no sign standing. The engine's way is on.</summary>
    protected virtual Task After() => Task.CompletedTask;

    protected void Fail(string what) => fails.Add(what);

    protected static string Arg(string name)
    {
        var args = OS.GetCmdlineUserArgs();
        for (int i = 0; i < args.Length; i++)
            if (args[i] == name && i + 1 < args.Length) return args[i + 1];
            else if (args[i].StartsWith(name + "=")) return args[i][(name.Length + 1)..];
        return null;
    }

    public override async void _Ready()
    {
        try { await Run(); }
        catch (Exception e) { fails.Add(e.ToString()); }
        if (Ms2Godot.Ui.Native.NativePictures.InFrame is { Count: > 0 } made) fails.Add("frames flattened or read what no worker was asked for: " + string.Join(", ", made));
        foreach (var f in fails) GD.Print($"{Title}: FAIL {f}");
        GD.Print($"{Title}: {(fails.Count == 0 ? "ALL OK" : "FAIL")}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    async Task Run()
    {
        var back = new CanvasLayer { Layer = -5 };
        back.AddChild(new ColorRect { Color = new Color(0.32f, 0.45f, 0.36f), Size = new Vector2(8000, 5000) });
        AddChild(back);
        Settings.OriginalInventory = true;
        Ui.Native.LetterLine.AsTheMovies = true;
        Layer = new CanvasLayer { Offset = UiScale.MovieOrigin };
        AddChild(Layer);
        Open();
        int pages = 0;
        foreach (string s in (Arg("--sizes") ?? "1280x720,1920x1080").Split(','))
        {
            var n = s.Split('x').Select(int.Parse).ToArray();
            GetWindow().ContentScaleMode = Window.ContentScaleModeEnum.Disabled;   // the window's own pixels, as in the game
            if (Array.IndexOf(OS.GetCmdlineUserArgs(), "--hdr") >= 0) SeenPicture.Linear(this);
            GetWindow().Size = new Vector2I(n[0], n[1]);
            UiScale.SetExtraScale(int.TryParse(Arg("--scale"), out int percent) ? percent : 100);
            await Frames(3);
            var window = GetViewport().GetVisibleRect().Size;
            if (window != new Vector2(n[0], n[1])) fails.Add($"the window is {window}, not {s}");
            float u = UiScale.For(window);
            Unit = u;
            Rescale(u);
            foreach (var (page, count, fill) in Pages(window / u))
            {
                if (Arg("--only") is { } only && !page.Contains(only)) continue;
                for (int from = 0, part = 0; from < count; part++, pages++)
                {
                    int start = from;
                    await Both($"{s}-{page}{part}", () => from = fill(start, u));
                    if (from <= start) { fails.Add($"{page}: nothing put"); break; }
                    Clear();
                }
            }
        }
        if (pages == 0) fails.Add("no page");
        Settings.OriginalInventory = false;
        await After();
    }

    /// <summary>Puts entries in rows, as many as the stage holds.</summary>
    protected static int Grid(Vector2 stage, int from, int count, float w, float h, Action<int, Vector2> put)
    {
        int columns = Math.Max(1, (int)(stage.X / w)), rows = Math.Max(1, (int)((stage.Y - 40) / h)), n = Math.Min(count - from, columns * rows);
        for (int i = 0; i < n; i++) put(from + i, new Vector2(w * (i % columns + 0.5f) + 0.35f, 40 + h * (i / columns + 0.6f) + 0.15f));
        return from + n;
    }

    async Task Both(string name, Action fill)
    {
        Way(true);
        fill();
        await Original();
        using var a = await Drawn();
        Way(false);
        if (AnyClip) fails.Add(name + ": the engine's way is not taken");
        using var b = await Drawn();
        int paints = Paints;
        await Frames(3);
        if (Gap is { } gap) fails.Add($"{name}: {gap}");
        if (Paints != paints) fails.Add($"{name}: {Paints - paints} paints at rest");
        // the shared pages are full and begun anew: what is drawn next is copied there again, and looks as before
        int pieces = Ui.Native.SignSheet.Count.Pieces;
        Ui.Native.SignSheet.Anew();
        Clear();
        fill();
        using (var d = await Drawn())
        {
            var (off, _, third) = TargetBarLookDriver.Compare(b, d);
            third.Dispose();
            if (off > 0) fails.Add($"{name}: {off} pixels differ after the shared pages were begun anew");
            if (pieces > 0 && Ui.Native.SignSheet.Count.Pieces == 0) fails.Add(name + ": nothing left the old pages");
        }
        // signs that stand while the interface gets another size look as those put up in it
        Clear();
        Rescale(Unit * 0.7f);
        fill();
        await Frames(2);
        Rescale(Unit);
        using (var d = await Drawn())
        {
            var (off, _, third) = TargetBarLookDriver.Compare(b, d);
            third.Dispose();
            if (off > 0) fails.Add($"{name}: {off} pixels differ after another interface size and back");
        }
        if (Ui.Native.SignSheet.OntoItself is > 0 and var onto) fails.Add($"{name}: {onto} pieces were copied from the page they went to");
        Way(true);
        await Original();
        using var c = await Drawn();
        var (apart, lines, picture) = TargetBarLookDriver.Compare(a, b, Rows);
        var (again, _, second) = TargetBarLookDriver.Compare(a, c);
        second.Dispose();
        GD.Print($"{Title}: {name}: {Shown} signs, {apart} pixels differ clearly, {lines} in lines one pixel wide");
        if (Judged && apart > (int.TryParse(Arg("--allow"), out int n) ? n : 60 * UiScale.ExtraScalePercent / 100)) fails.Add($"{name}: {apart} pixels differ");
        if (again > 0) fails.Add($"{name}: {again} pixels differ after switching there and back");
        if (Arg("--out") is { } dir) picture.SavePng(Path.Combine(dir, name + ".png"));
        picture.Dispose();
    }

    static void Way(bool original)
    {
        Settings.OriginalInventory = original;
        HeadSigns.ShowAsChosen();
    }

    protected async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    async Task<Image> Drawn()
    {
        await Frames(2);
        for (int i = 0; i < 600 && !Settled; i++) await Frames(1);
        if (!Settled) fails.Add("a part of the signs never came");
        await Frames(1);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        return SeenPicture.Of(GetViewport());
    }
}
