using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Godot;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// How long a window's first open holds up the game right after a field was entered (res://tests/window_first_open.tscn). It enters a
/// field behind the loading screen (--field, default the first town), opens each window of the game menu in the first frames after it,
/// the world map first, closes it, and opens it once more. It writes for each: the open call's time, how much of it the main thread
/// worked (the rest it waited), and the longest frame of the next 20.
/// <para>It fails when a table of the windows (<see cref="WindowTables"/>) was not read when the loading screen went: the open would
/// wait for it. The times are only written down, they depend on what else the PC does.</para>
/// <para>Args after `--`: --field XBLOCK; --window-ui=native|classic; --load-only ends when the field is there;
/// --windows N opens the first N only (the world map is the first).</para>
/// </summary>
public partial class FirstOpenCheck : Node
{
    public override void _Ready()
    {
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new FirstOpenDriver { Name = "FirstOpenDriver" });
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

public partial class FirstOpenDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    [StructLayout(LayoutKind.Sequential)] struct Time2 { public long Seconds, Nanoseconds; }
    [DllImport("libc")] static extern int clock_gettime(int clock, out Time2 time);

    /// <summary>What this thread worked, in ms (Linux; elsewhere 0).</summary>
    static double Worked()
    {
        if (!OperatingSystem.IsLinux()) return 0;
        clock_gettime(3, out var t);
        return t.Seconds * 1e3 + t.Nanoseconds / 1e6;
    }

    async Task Frame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

    public override void _Ready() => _ = Guarded();

    async Task Guarded()
    {
        bool ok = false;
        try { ok = await Run(); }
        catch (Exception e) { GD.Print("first open: FAIL " + e); }
        GD.Print("first open: " + (ok ? "OK" : "FAIL"));
        GetTree().Quit(ok ? 0 : 1);
    }

    static HashSet<MovieDialog> Shown(Node root)
    {
        var all = new HashSet<MovieDialog>();
        void Walk(Node n)
        {
            if (n is MovieDialog m) { if (!m.Released) all.Add(m); return; }
            for (int i = 0, c = n.GetChildCount(); i < c; i++) Walk(n.GetChild(i));
        }
        Walk(root);
        return all;
    }

    async Task<bool> Run()
    {
        ulong start = Godot.Time.GetTicksMsec();
        HudScene hud = null;
        while ((hud = GetTree().CurrentScene as HudScene) == null || !Field.LoadComplete)
        {
            if (Godot.Time.GetTicksMsec() - start > 400_000) { GD.Print("first open: FAIL no field after 400 s"); return false; }
            await Frame();
        }
        var assets = typeof(HudScene).GetField("assets", Private)!.GetValue(hud) as UiAssets;
        var reads = WindowTables.Prefetch(assets!.Packs, GameOptions.StringLanguage);     // the load's own task
        bool read = reads.IsCompletedSuccessfully && WindowTables.Failed == 0;
        GD.Print($"first open: field ready after {Godot.Time.GetTicksMsec() - start} ms, the windows' tables are {(read ? "read" : $"NOT read, {WindowTables.Failed} failed")}");

        if (Array.IndexOf(OS.GetCmdlineUserArgs(), "--load-only") >= 0) return read;
        var toggle = typeof(HudScene).GetMethod("GameMenuToggle", Private)!;
        var ids = GameMenuBindings.BoundUiIds.OrderBy(i => i == WorldMapController.UiId ? 0 : 1).ThenBy(i => i).ToArray();
        if (Array.IndexOf(OS.GetCmdlineUserArgs(), "--windows") is >= 0 and var at) ids = ids[..int.Parse(OS.GetCmdlineUserArgs()[at + 1])];
        foreach (int id in ids)
        {
            var before = Shown(GetTree().Root);
            var first = await Open(hud, toggle, id);
            var made = Shown(GetTree().Root).Except(before).ToList();
            if (made.Count == 0) continue;
            string movie = string.Join(" ", made.Select(m => m.Host?.Controller?.Movie));
            foreach (var w in Ms2Godot.Ui.Native.NativeWindowArt.Work.Where(w => made.Any(m => string.Equals(m.Host?.Controller?.Movie, w.Movie, StringComparison.OrdinalIgnoreCase))))
                GD.Print($"first open: art of {w.Movie}: {w.Pictures} pictures, {w.Bytes >> 10} KB, {w.Ms:0.0} ms on its worker");
            await Open(hud, toggle, id);     // the toggle closes it
            for (int i = 0; i < 60; i++) await Frame();
            foreach (var m in made) if (IsInstanceValid(m) && !m.Released) m.Host?.Controller?.Close();
            for (int i = 0; i < 60; i++) await Frame();
            var again = await Open(hud, toggle, id);
            foreach (var m in Shown(GetTree().Root).Except(before)) m.Host?.Controller?.Close();
            for (int i = 0; i < 60; i++) await Frame();
            GD.Print($"first open: 0x{id:x} {movie}: open {first.Call:0.0} ms (worked {first.Worked:0.0}), longest frame after it {first.Longest:0.0} ms; again {again.Call:0.0} ({again.Worked:0.0}), {again.Longest:0.0} ms");
        }
        return read;
    }

    async Task<(double Call, double Worked, double Longest)> Open(HudScene hud, MethodInfo toggle, int id)
    {
        double w = Worked();
        long t = System.Diagnostics.Stopwatch.GetTimestamp();
        toggle.Invoke(hud, new object[] { id });
        double call = System.Diagnostics.Stopwatch.GetElapsedTime(t).TotalMilliseconds, worked = Worked() - w, longest = 0;
        await Frame();
        for (int i = 0; i < 20; i++)
        {
            t = System.Diagnostics.Stopwatch.GetTimestamp();
            await Frame();
            longest = Math.Max(longest, System.Diagnostics.Stopwatch.GetElapsedTime(t).TotalMilliseconds);
        }
        return (call, worked, longest);
    }
}
