using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Pack;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/atlas_readahead.tscn) of a dialog open's atlas read-ahead (<see cref="UiAssets.ReadAtlases"/>,
/// which MovieDialog asks after the dialog's load with the atlases its first sync draws):
/// <list type="bullet">
/// <item>a reader reads and decodes the named atlases, at most <see cref="UiAssets.AtlasesWaiting"/> ahead of the
/// main thread; the first <see cref="UiAssets.Atlas"/> of each read one reads nothing on the main thread (the former
/// shape read every atlas there) and makes the pixels of the archive's file;</item>
/// <item>an atlas made already is not read again, <see cref="UiAssets.DropAtlasReads"/> lets go of what no frame took (a later
/// Atlas of a dropped file reads it on the main thread, the same pixels), and MS2_UICACHE=off reads nothing ahead;</item>
/// <item>many opens at once read on <see cref="UiAssets.AtlasReaders"/> shared readers at most, not one each (the former
/// shape ran a pool task per open);</item>
/// <item>an atlas that stands behind the ones a window not drawn yet holds is read for the next dialog that names it (the
/// bag's, queued for the message box made ahead: the main thread read it at the bag's first open);</item>
/// <item>a dialog that opens hidden (the casting bar, hidden at load) reads nothing ahead and lets go of nothing, and the
/// same movie opened shown reads ahead what it draws, all of it taken by its first sync (the former shape read the
/// layout's every atlas for both, and let go of the hidden one's at its second frame).</item>
/// <item>a dialog its controller hides at its load until its data comes (the skill book) reads ahead what it draws once
/// shown and keeps it until then, the main thread reading none; a HUD entity shown at load that draws nothing yet (a buff
/// balloon) reads nothing ahead.</item>
/// </list>
/// Needs MS2_DATA (or local.cfg). Quits with 0 when it holds, else 1.
/// </summary>
public partial class AtlasReadAheadCheck : Node
{
    static readonly string[] Movies = { "uiemoticon", "uirevivaldialog", "uirewardnotify", "uiinventorydialog", "uiquestdialog", "uioptiondialog",
        "uicharacterinfodialog", "uiskilldialog", "uimaildialog", "uishopdialog", "uiworldmapdialog", "uisystemtext" };

    public override async void _Ready()
    {
        var fails = new List<string>();
        void Is(bool ok, string what) { if (!ok) fails.Add(what); }
        var packs = PackSet.Shared(Settings.DataDir);
        var assets = new UiAssets(packs);

        // two movies with three or more atlases each, none shared
        var picked = new List<(string Movie, System.Text.Json.Nodes.JsonObject Layout, List<string> Files)>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in Movies)
        {
            if (picked.Count == 2) break;
            System.Text.Json.Nodes.JsonObject layout;
            try { layout = assets.LoadLayout(m); } catch (Exception) { continue; }
            // the atlases another picked movie names are made by then (not read again), so only this one's own count
            var files = Files(layout).Where(f => !used.Contains(f) && packs.FindByFileName("Resource/Gfx", f) != null).ToList();
            GD.Print($"atlas read-ahead: {m} names {files.Count} atlases of its own");
            if (files.Count < 3) continue;
            used.UnionWith(files);
            picked.Add((m, layout, files));
        }
        Is(picked.Count == 2, $"two movies with 3+ atlases ({picked.Count})");
        if (picked.Count < 2) { Finish(fails); return; }

        // each one's pixels as the archive's file converts, with no reader and no reused buffer
        var plain = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in used)
            plain[f] = Ms2.Formats.Pixels.DdsPixels.ToRgba(packs.Read("Resource/Gfx", packs.FindByFileName("Resource/Gfx", f)), out _, out _);
        Is(plain.Values.All(b => b != null), "every atlas loads");

        // the first movie: read ahead, at most AtlasesWaiting ahead of the main thread
        var (movie, first, files1) = picked[0];
        int mainBefore = UiAssets.AtlasMainReads;
        var reads = assets.ReadAtlases(files1, movie);
        Is(reads != null && reads.Files.Count == files1.Count, $"{movie}: {files1.Count} atlases to read ahead ({reads?.Files.Count})");
        if (reads == null) { Finish(fails); return; }
        int ahead = Math.Min(files1.Count, UiAssets.AtlasesWaiting);
        for (int i = 0; i < 600 && reads.Read < ahead; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        for (int i = 0; i < 10; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Is(reads.Read == ahead, $"{movie}: the worker read {reads.Read} atlases before the main thread took one (cap {ahead})");
        for (int i = 0; i < files1.Count; i++)
        {
            var f = reads.Files[i].File;
            var tex = assets.Atlas(f);
            Is(tex != null && tex.GetImage().GetData().AsSpan().SequenceEqual(plain[f]), $"{f}: the read-ahead atlas's pixels differ from the plain read");
            Is(UiAssets.AtlasMainReads == mainBefore, $"{f}: the main thread read the atlas ({UiAssets.AtlasMainReads - mainBefore} reads)");
            // the worker goes on with the next one once one is taken
            for (int k = 0; k < 600 && i + 1 < files1.Count && reads.Files[i + 1].State < 2; k++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        Is(reads.Taken == files1.Count, $"{movie}: every read atlas was taken ({reads.Taken} of {files1.Count})");
        UiAssets.DropAtlasReads(reads);
        Is(assets.ReadAtlases(files1, movie) == null, $"{movie}: atlases made already were read again");

        // the second movie: dropped before any is taken
        var (movie2, second, files2) = picked[1];
        var reads2 = assets.ReadAtlases(files2, movie2);
        for (int i = 0; i < 600 && reads2 != null && reads2.Read < Math.Min(files2.Count, UiAssets.AtlasesWaiting); i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        UiAssets.DropAtlasReads(reads2);
        int taken2 = reads2?.Taken ?? -1;
        mainBefore = UiAssets.AtlasMainReads;
        var f2 = reads2?.Files[0].File ?? files2[0];
        var t2 = assets.Atlas(f2);
        Is(reads2 != null && reads2.Files.Count == files2.Count && taken2 == 0 && UiAssets.AtlasMainReads == mainBefore + 1,
            $"{movie2}: a dropped read-ahead was taken or not read on the main thread ({reads2?.Files.Count} named, {taken2} taken)");
        Is(t2 != null && t2.GetImage().GetData().AsSpan().SequenceEqual(plain[f2]), $"{f2}: the main thread's read differs");

        LetGoBeforeAReader(packs, picked[1].Files[^1], Is);
        await Packed(assets, packs, picked[1].Files.Skip(1).ToList(), plain, Is);
        await Shared(Is);

        // MS2_UICACHE=off: no read-ahead (the archive is read as before)
        var was = System.Environment.GetEnvironmentVariable("MS2_UICACHE");
        System.Environment.SetEnvironmentVariable("MS2_UICACHE", "off");
        Is(assets.ReadAtlases(files2, movie2) == null, "MS2_UICACHE=off read ahead");
        System.Environment.SetEnvironmentVariable("MS2_UICACHE", was);

        // many opens at once: the other movies' own atlases, read ahead together, on the shared readers only
        var burst = new List<(string Movie, List<string> Files)>();
        foreach (var m in Movies)
        {
            if (picked.Any(p => p.Movie == m)) continue;
            try
            {
                var files = Files(assets.LoadLayout(m)).Where(f => !used.Contains(f) && packs.FindByFileName("Resource/Gfx", f) != null).ToList();
                if (files.Count == 0) continue;
                used.UnionWith(files);
                burst.Add((m, files));
            }
            catch (Exception) { }
        }
        Is(burst.Count > UiAssets.AtlasReaders, $"more opens with atlases than readers ({burst.Count})");
        UiAssets.AtlasReadsPeak = 0;
        var many = burst.Select(b => assets.ReadAtlases(b.Files, b.Movie)).Where(r => r != null).ToList();
        bool AllRead() => many.All(r => r.Read >= Math.Min(r.Files.Count, UiAssets.AtlasesWaiting));
        for (int i = 0; i < 600 && !AllRead(); i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Is(AllRead(), $"the readers read every open's first atlases ({many.Sum(r => r.Read)})");
        Is(UiAssets.AtlasReadsPeak is > 0 and <= UiAssets.AtlasReaders,
            $"{many.Count} opens read {UiAssets.AtlasReadsPeak} atlases at once (readers {UiAssets.AtlasReaders})");
        // one that no reader comes to before its dialog is drawn, named by another dialog
        var held = many.Find(r => r.Waiting == UiAssets.AtlasesWaiting && r.Files.Exists(f => f.State == 0));
        Is(held != null, "no open holds its first atlases with one queued behind them");
        if (held != null)
        {
            var behind = held.Files.Find(f => f.State == 0).File;
            int named = UiAssets.AtlasReadsNamed, main = UiAssets.AtlasMainReads, waiting = held.Waiting;
            var next = assets.ReadAtlases(new[] { behind }, "next");
            if (next != null) UiAssets.WaitRead(next);
            var tex = assets.Atlas(behind);
            Is(next is { Taken: 1 } && UiAssets.AtlasMainReads == main, $"{behind}, queued for {held.Name}: the main thread read it for the next dialog");
            Is(tex != null && tex.GetImage().GetData().AsSpan().SequenceEqual(Ms2.Formats.Pixels.DdsPixels.ToRgba(packs.Read("Resource/Gfx", packs.FindByFileName("Resource/Gfx", behind)), out _, out _)),
                $"{behind}: read for the next dialog, its pixels differ");
            Is(held.Waiting == waiting && UiAssets.AtlasReadsNamed == named, $"{held.Name}: {held.Waiting} of {waiting} atlases still wait, {UiAssets.AtlasReadsNamed - named} named twice");
            UiAssets.DropAtlasReads(next);
        }
        // the same while a reader is still on the last of the four: no reader comes to what stands behind them either
        held = many.Find(r => r.Waiting == UiAssets.AtlasesWaiting && r.Files.Exists(f => f.State == 0));
        Is(held != null, "no second atlas is queued behind an open's first ones");
        if (held != null)
        {
            var behind = held.Files.Find(f => f.State == 0).File;
            int main = UiAssets.AtlasMainReads;
            held.Waiting--;
            held.Reading++;
            var next = assets.ReadAtlases(new[] { behind }, "next");
            held.Reading--;
            held.Waiting++;
            if (next != null) UiAssets.WaitRead(next);
            assets.Atlas(behind);
            Is(next is { Taken: 1 } && UiAssets.AtlasMainReads == main, $"{behind}, queued for {held.Name} with one still being read: the main thread read it for the next dialog");
            UiAssets.DropAtlasReads(next);
        }
        foreach (var r in many) UiAssets.DropAtlasReads(r);
        GD.Print($"atlas read-ahead: {many.Count} opens at once, at most {UiAssets.AtlasReadsPeak} read at once");

        // real opens: the casting bar hidden at load, then the same movie shown
        var cast = new Ms2.Ui.Hud.CastingBarController();
        var castFiles = Files(assets.LoadLayout(cast.Movie)).Where(f => packs.FindByFileName("Resource/Gfx", f) != null).ToList();
        var tables = Ms2.Ui.GameTables.Shared(packs, assets.Language);
        // a dialog opened, and shown at frame showAt when its controller hid it at its load (as the skill book's tab packet does)
        async System.Threading.Tasks.Task<(int Named, int LetGo, int Main)> Open(Ms2.Ui.UiController c, int showAt = 0)
        {
            int named = UiAssets.AtlasReadsNamed, letGo = UiAssets.AtlasReadsLetGo, main = UiAssets.AtlasMainReads;
            var d = new MovieDialog(assets, c, new Ms2.Ui.UiModel(tables), new Vector2(1280, 720));
            AddChild(d);
            for (int i = 0; i < showAt + 4; i++)
            {
                if (showAt > 0 && i == showAt) d.Host.SetVisible(d.Host.Entity, true);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            Is(d.Loaded, $"{c.Movie} ({c.GetType().Name}) loads");
            d.QueueFree();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            return (UiAssets.AtlasReadsNamed - named, UiAssets.AtlasReadsLetGo - letGo, UiAssets.AtlasMainReads - main);
        }
        var hidden = await Open(cast);
        Is(hidden.Named == 0 && hidden.LetGo == 0, $"{cast.Movie} hidden at load: {hidden.Named} atlases read ahead, {hidden.LetGo} let go");
        var shown = await Open(new ShownMovie("uicastingbar", "startCasting", false));
        Is(shown.Named == castFiles.Count && shown.Main == 0,
            $"{cast.Movie} shown: {shown.Named} of its {castFiles.Count} atlases read ahead, {shown.LetGo} let go, {shown.Main} read on the main thread");
        // a dialog its controller hides at its load until its data comes (the job change skill book until its tab packet),
        // shown ten frames later: it names what it draws once shown and keeps them for that frame, which takes them all
        var made = new HashSet<string>(picked.SelectMany(p => p.Files).Concat(castFiles), StringComparer.OrdinalIgnoreCase);
        var tree = new ShownMovie("uiskillbooktreedialog_jobchange01", "setRemainSkillPoint", true, hideAtLoad: true);
        var treeFiles = Files(assets.LoadLayout(tree.Movie)).Where(f => !made.Contains(f) && packs.FindByFileName("Resource/Gfx", f) != null).ToList();
        var later = await Open(tree, showAt: 10);
        Is(later.Named > 1 && later.LetGo == 0 && later.Main == 0,
            $"{tree.Movie} shown after its load: {later.Named} atlases read ahead, {later.LetGo} let go, {later.Main} read on the main thread");
        // a HUD entity shown at its load that draws nothing yet (a buff balloon before any buff) names none and lets none go
        var balloon = new Ms2.Ui.Hud.BuffBalloonController();
        var empty = await Open(balloon);
        Is(empty.Named == 0 && empty.LetGo == 0, $"{balloon.Movie} drawing nothing: {empty.Named} atlases read ahead, {empty.LetGo} let go");
        GD.Print($"atlas read-ahead: {tree.Movie} shown later {later.Named} named {later.LetGo} let go {later.Main} main reads; {balloon.Movie} empty {empty.Named} named {empty.LetGo} let go");
        GD.Print($"atlas read-ahead: {picked[0].Movie} {files1.Count} and {movie2} {files2.Count} atlases");
        Finish(fails);
    }

    /// <summary>Two windows that draw from the same atlases: the one that asked first goes before the other is drawn, at any moment of
    /// the read. The other's first frame finds them read all the same, and nothing is left behind when it goes too.</summary>
    async System.Threading.Tasks.Task Shared(Action<bool, string> Is)
    {
        const string movie = Ui.Native.RewardNotifyCanvas.Movie;
        // a set of packs of its own each time: no atlas is there yet
        async System.Threading.Tasks.Task Case(string what, int frames, bool twoGo, bool phone, bool drawn = false)
        {
            var was = UiAssets.PacksWaiting;
            int after = UiAssets.PackAfterMs;
            (UiAssets.PacksWaiting, UiAssets.PackAfterMs) = (phone, 30);
            try
            {
                using var own = new PackSet(Settings.DataDir);
                var ui = new UiAssets(own);
                Ui.Native.NativeWindowArt Art() => Ui.Native.NativeWindowArt.Finish(null, ui, movie, Ui.Native.RewardNotifyCanvas.Ask);
                var arts = new List<Ui.Native.NativeWindowArt> { Art(), Art(), Art() };
                for (int i = 0; i < frames; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                if (drawn)
                {
                    // it takes them all, and one of the others asks when they are there; no picture holds them any more after it
                    foreach (var f in arts[0].Files) ui.Atlas(f);
                    arts[2].EndReads();
                    arts[2] = Art();
                }
                arts[0].EndReads();
                if (drawn)
                {
                    ui.LetGoRecent();
                    for (int i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
                    Is(arts[1].Files.All(f => ui.AtlasThere(f, out _)), $"{what}: the window that asked before it was drawn lost an atlas");
                    arts[1].EndReads();
                }
                if (twoGo) arts[1].EndReads();
                var last = arts[2];
                last.Opened();
                for (int i = 0; i < 600 && !last.PagesRead(); i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                int main = UiAssets.AtlasMainReads, waits = UiAssets.AtlasWaits, took = 0;
                foreach (var f in last.Files.Take(UiAssets.AtlasesWaiting)) if (ui.Atlas(f) != null) took++;
                Is(took > 1, $"{movie}: {took} atlases, the check of two windows proves nothing");
                Is(UiAssets.AtlasMainReads == main, $"{what}: the window that stays reads {UiAssets.AtlasMainReads - main} of {took} atlases in its first frame");
                foreach (var a in arts) a.EndReads();
                for (int i = 0; i < 300 && last.Files.Any(ui.AtlasNamed); i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                Is(ui.ReadAheadBytes == 0 && !last.Files.Any(ui.AtlasNamed), $"{what}: {ui.ReadAheadBytes} bytes stay read after all windows went");
                GD.Print($"atlas read-ahead: {what}: {UiAssets.AtlasMainReads - main} of {took} read by the frame, {UiAssets.AtlasWaits - waits} waited for");
            }
            finally { (UiAssets.PacksWaiting, UiAssets.PackAfterMs) = (was, after); }
        }
        await Case("one goes at once", 0, false, false);
        await Case("one goes while they are read", 1, false, false);
        await Case("one goes when they are read", 60, false, false);
        await Case("two go", 60, true, false);
        await Case("one goes, on a phone", 60, false, true);
        await Case("one is drawn and goes", 60, false, false, drawn: true);
    }

    /// <summary>A queued atlas is let go of before any reader came to it: who waits for the readers goes on.</summary>
    static void LetGoBeforeAReader(PackSet packs, string file, Action<bool, string> Is)
    {
        using var open = new System.Threading.ManualResetEventSlim();
        // ahead of the reader in the pool's queue
        var busy = Enumerable.Range(0, 4 * System.Environment.ProcessorCount).Select(_ => System.Threading.Tasks.Task.Run(() => open.Wait())).ToArray();
        System.Threading.Thread waiter = null;
        try
        {
            var reads = new UiAssets(packs).ReadAtlases([file], "let go of");
            Is(reads != null, $"{file} is there already: nothing to let go of");
            if (reads == null) return;
            waiter = new System.Threading.Thread(() => UiAssets.WaitRead(reads)) { IsBackground = true };
            waiter.Start();
            for (int i = 0; i < 1000 && (waiter.ThreadState & System.Threading.ThreadState.WaitSleepJoin) == 0; i++) System.Threading.Thread.Sleep(1);
            Is(waiter.IsAlive && reads.Read == 0, $"{file} was read before it was let go of");
            UiAssets.DropAtlasReads(reads);
        }
        finally { open.Set(); }
        System.Threading.Tasks.Task.WaitAll(busy);
        Is(waiter.Join(2000), "who waits for an atlas let go of before a reader came to it waits for ever");
    }

    /// <summary>On a phone: what waits is packed after a while, on a worker, and gives the same pixels at its take; one let go or taken while
    /// it is packed, too.</summary>
    async System.Threading.Tasks.Task Packed(UiAssets assets, PackSet packs, List<string> files, Dictionary<string, byte[]> plain, Action<bool, string> Is)
    {
        var (was, after) = (UiAssets.PacksWaiting, UiAssets.PackAfterMs);
        (UiAssets.PacksWaiting, UiAssets.PackAfterMs) = (true, 60);
        try
        {
            foreach (var f in files) assets.Atlas(f)?.Dispose();
            assets.LetGoRecent();
            var fresh = new UiAssets(PackSet.Shared(Settings.DataDir));
            var reads = fresh.ReadAtlases(files, "packed");
            Is(reads != null, "nothing to read ahead for the packed check");
            if (reads == null) return;
            UiAssets.WaitRead(reads);
            long raw = reads.Files.Where(r => r.State == 2).Sum(r => (long)plain[r.File].Length), large = reads.Files.Count(r => r.State == 2 && plain[r.File].Length >= UiAssets.PackLeast);
            Is(large > 0, "no large atlas waits");
            for (int i = 0; i < 600 && reads.Files.Count(r => r.State == 2 && r.Pixels?.Packed != null) < large; i++) await ToSignal(GetTree().CreateTimer(0.01), SceneTreeTimer.SignalName.Timeout);
            long held = reads.Snapshot().HeldBytes;
            GD.Print($"atlas read-ahead: {raw / 1048576.0:F1} MB that wait are held in {held / 1048576.0:F1} MB");
            Is(held < raw * 0.6, $"{held} bytes held for {raw} that wait");
            int main = UiAssets.AtlasMainReads;
            foreach (var r in reads.Files.ToList())
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var tex = fresh.Atlas(r.File);
                GD.Print($"atlas read-ahead: {r.File} {plain[r.File].Length / 1048576.0:F1} MB taken in {sw.Elapsed.TotalMilliseconds:F1} ms");
                Is(tex != null && tex.GetImage().GetData().AsSpan().SequenceEqual(plain[r.File]), $"{r.File}: packed and unpacked, its pixels differ");
            }
            Is(UiAssets.AtlasMainReads == main, "a packed atlas was read again on the main thread");

            // a dialog that has none left to read: one is taken, the others are unpacked with it and packed again when no frame takes them
            var few = files.Where(f => plain[f].Length >= UiAssets.PackLeast).Take(UiAssets.AtlasesWaiting - 1).ToList();
            Is(few.Count > 1, $"{few.Count} large atlases for the check of the ones left");
            assets.LetGoRecent();
            fresh = new UiAssets(PackSet.Shared(Settings.DataDir));
            foreach (var f in files) fresh.Atlas(f)?.Dispose();
            fresh.LetGoRecent();
            fresh = new UiAssets(PackSet.Shared(Settings.DataDir));
            reads = fresh.ReadAtlases(few, "packed again");
            if (reads == null) { Is(false, "nothing to read ahead for the check of the ones left"); return; }
            int Raw() => reads.Files.Count(r => r.State == 1 || r.State == 2 && r.Pixels?.Packed == null);
            async System.Threading.Tasks.Task Settle() { for (int i = 0; i < 300 && Raw() > 0; i++) await ToSignal(GetTree().CreateTimer(0.01), SceneTreeTimer.SignalName.Timeout); }
            UiAssets.WaitRead(reads);
            await Settle();
            Is(Raw() == 0, $"{Raw()} of {few.Count} atlases not packed");
            await ToSignal(GetTree().CreateTimer(0.2), SceneTreeTimer.SignalName.Timeout);      // the packing worker has ended
            fresh.Atlas(few[0])?.Dispose();
            await ToSignal(GetTree().CreateTimer(0.03), SceneTreeTimer.SignalName.Timeout);
            await Settle();
            GD.Print($"atlas read-ahead: {few.Count} atlases, one taken, {Raw()} of the others left unpacked");
            Is(Raw() == 0, $"{Raw()} atlases stay unpacked after another of their dialog was taken");
            foreach (var f in few) Is(fresh.Atlas(f)?.GetImage().GetData().AsSpan().SequenceEqual(plain[f]) == true, $"{f}: packed twice, its pixels differ");
        }
        finally { (UiAssets.PacksWaiting, UiAssets.PackAfterMs) = (was, after); }
    }

    /// <summary>A movie shown at load with no game behind it (the real casting bar is hidden then); with
    /// <paramref name="hideAtLoad"/> hidden at the end of its load as the skill book's controller does until its tab packet.</summary>
    sealed class ShownMovie(string movie, string entityMethod, bool dialog, bool hideAtLoad = false) : Ms2.Ui.UiController
    {
        public override string Movie => movie;
        protected override string EntityMethod => entityMethod;
        protected override bool IsDialog => dialog;
        public override void OnLoadComplete()
        {
            base.OnLoadComplete();
            if (hideAtLoad) Host.SetVisible(Host.Entity, false);
        }
    }

    /// <summary>The atlas files of a movie's layout and of its libraries, once each.</summary>
    internal static IEnumerable<string> Files(System.Text.Json.Nodes.JsonObject layout)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        IEnumerable<System.Text.Json.Nodes.JsonNode> images = (Ms2.Swf.LayoutPart.Of(layout["images"]) as System.Text.Json.Nodes.JsonArray ?? new()).AsEnumerable();
        if (layout["library"] is System.Text.Json.Nodes.JsonObject lib)
            foreach (var (_, v) in lib) images = images.Concat(Ms2.Swf.LayoutPart.Of(v?["images"]) as System.Text.Json.Nodes.JsonArray ?? new());
        foreach (var n in images)
            if (n?["file"] is System.Text.Json.Nodes.JsonValue v && v.TryGetValue<string>(out var f) && f.Length > 0 && seen.Add(f)) yield return f;
    }

    void Finish(List<string> fails)
    {
        GD.Print($"atlas read-ahead: {(fails.Count == 0 ? "ok" : "FAIL " + string.Join("; ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
