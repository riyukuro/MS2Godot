using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check: the kill counter (uikillcount) shown by three quick kills, its movie ticked by hand and synced. The
/// grade clip's particle flipbooks (export_effect_particle1, m_particle01/02) stop on their frame 60, an empty frame after
/// the last image's removal: once stopped there, no node of the view under a particle clip draws anything. The same holds
/// for a second show after the first one's hide, which reuses the grade clip (GitHub issue #99).
/// </summary>
public partial class KillCountParticleCheck : Node
{
    public override async void _Ready()
    {
        var fails = new List<string>();
        try { await Run(fails); }
        catch (Exception e) { fails.Add(e.ToString()); }
        GD.Print($"kill count particles: {(fails.Count == 0 ? "ok" : $"FAIL ({fails.Count})\n  " + string.Join("\n  ", fails.Take(40)))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    static IEnumerable<AsDisplayObject> Tree(AsDisplayObject o)
    {
        yield return o;
        if (o is AsContainer c) foreach (var ch in c.Children) foreach (var x in Tree(ch)) yield return x;
    }

    static IEnumerable<Node> Nodes(Node n)
    {
        yield return n;
        foreach (var ch in n.GetChildren()) foreach (var x in Nodes(ch)) yield return x;
    }

    /// <summary>The nodes under a holder that are drawn: visible all the way up to the holder, and holding something to draw.</summary>
    static List<string> Drawn(Node2D holder)
    {
        var r = new List<string>();
        foreach (var n in Nodes(holder))
        {
            if (n == holder || n is not CanvasItem ci) continue;
            bool vis = true;
            for (Node p = n; p != null && p != holder; p = p.GetParent()) if (p is CanvasItem pc && !pc.Visible) { vis = false; break; }
            if (vis && n.GetChildCount() == 0) r.Add($"{n.Name} ({n.GetType().Name})");
        }
        return r;
    }

    async System.Threading.Tasks.Task Run(List<string> fails)
    {
        var assets = new UiAssets(PackSet.Shared(Settings.DataDir));
        uint now = 100_000;
        var c = new KillCountController { TickMs = () => now, Random45 = () => 4, Balloon = _ => { } };
        var model = new UiModel(GameTables.Shared(assets.Packs, assets.Language));
        var dlg = new MovieDialog(assets, c, model, new Vector2(1920, 1080));
        dlg.View.AutoPlay = false;
        AddChild(dlg);
        if (!dlg.Loaded) { fails.Add("uikillcount did not load"); return; }
        var player = dlg.Player;
        void Frame() { player.Tick(); dlg.View.Sync(); }
        for (int i = 0; i < 30; i++) Frame();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        const long self = 0x1000_0001;
        var root = (AsDisplayObject)dlg.Host.Entity;
        // one show, then (GitHub issue #99) the window passes, the hide plays out and the effect removes itself; a second
        // show reuses the same grade clip and must play its particles out again
        for (int show = 1; show <= 2; show++)
        {
            for (int k = 0; k < 3; k++) { now += 500; c.OnHitRecord(self, self, true, 1000, 0, false, 20, 20); for (int i = 0; i < 3; i++) Frame(); }
            if (c.Shown != 3) fails.Add($"show {show}: the counter shows {c.Shown}, not 3");
            var parts = Tree(root).OfType<AsMovieClip>().Where(m => m.InstanceName is "m_particle01" or "m_particle02").ToList();
            if (parts.Count != 2) { fails.Add($"show {show}: {parts.Count} particle clips, not 2"); return; }
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            foreach (var p in parts)
                if (dlg.View.HolderOf(p) is not { } h || Drawn(h).Count == 0) fails.Add($"show {show}: {p.InstanceName} draws nothing while it plays (frame {p.currentFrame})");
            for (int t = 0; t < 70; t++) Frame();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            foreach (var p in parts)
            {
                var h = dlg.View.HolderOf(p);
                var drawn = h == null ? new List<string>() : Drawn(h);
                GD.Print($"kill count particles: show {show} {p.InstanceName} frame {p.currentFrame} playing {p.isPlaying} children {p.Children.Count} drawn nodes {drawn.Count}");
                if (p.isPlaying || p.currentFrame != 60) fails.Add($"show {show}: {p.InstanceName} at frame {p.currentFrame}, playing {p.isPlaying}: not stopped on frame 60");
                if (drawn.Count > 0) fails.Add($"show {show}: {p.InstanceName} stopped on frame 60 still draws {string.Join(", ", drawn.Take(5))}");
            }
            if (show == 1)
            {
                now += 5000; c.Process();
                for (int i = 0; i < 40; i++) Frame();
                if (root.visible) fails.Add("the counter is still shown after its hide played out");
            }
        }
    }
}
