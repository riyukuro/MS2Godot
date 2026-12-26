using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

public partial class RemoteEntryCostCheck
{
    /// <summary>
    /// The picture of other players on the engine's poses against the skeleton's (res://tests/remote_pose_picture.tscn, drawn):
    /// MS2_POSE_PLAYERS (default 30) players in mixed gear are held still at a few moments of their clip and drawn twice on
    /// each route. A pixel that changes between two pictures of one route (an effect, the wind) is left out; of the others at
    /// most <see cref="PictureOver"/> of those the players cover may differ by more than <see cref="PictureStep"/> of 255.
    /// MS2_ENTRY_SHOT=&lt;path without ending&gt; saves the pictures.
    /// </summary>
    async Task Pictures()
    {
        string shot = System.Environment.GetEnvironmentVariable("MS2_ENTRY_SHOT");
        int count = System.Environment.GetEnvironmentVariable("MS2_POSE_PLAYERS") is { Length: > 0 } v ? int.Parse(v) : 30;
        layer.PetAdded = _ => { };
        rides.Clear(); pets.Clear();
        for (int i = 0; i < 120; i++) await Frame();
        var (none, _) = await Two();
        var g = Group(count);
        await Pass("crowd", g, () => g.ForEach(Send), false, true);
        for (int i = 0; i < 1500 && layer.Poses is { Settled: false }; i++) await Frame();
        var poses = layer.Poses;
        Check(poses != null, "this engine has no poses for players");
        if (poses == null) return;
        GD.Print("pose picture: " + poses.Line());
        Check(poses.PosedNow == count, $"{poses.PosedNow} of {count} players are on the engine's poses");
        // Until all stand: one still landing has the fall in its blend, which a paused player never finishes, and only the
        // skeleton's picture would show it.
        var pcs = g.Select(p => layer.PcOf(p.User.ObjectId)).ToList();
        ulong limit = Time.GetTicksMsec() + 20000, since = 0;
        while (Time.GetTicksMsec() < limit && (since == 0 || Time.GetTicksMsec() - since < 1000))
        {
            await Frame();
            if (!pcs.All(pc => pc.Anim.AssignedAnimation.ToString().StartsWith("idle", StringComparison.Ordinal))) since = 0;
            else if (since == 0) since = Time.GetTicksMsec();
        }
        Check(since != 0, "not every player came to stand");
        layer.ProcessMode = ProcessModeEnum.Disabled;
        foreach (var pc in pcs) pc.Anim.Pause();
        var posed = new List<(byte[], byte[])>();
        var at = new[] { 0.0, 0.5, 1.4 };
        foreach (double t in at)
        {
            foreach (var pc in pcs) { pc.Anim.Seek(t, true); pc.Baked.MirrorDue = true; pc.Baked.MirrorFade = 0; }
            poses._Process(0);
            posed.Add(await Two(shot == null ? null : $"{shot}-{posed.Count}-posed.png"));
        }
        Check(poses.PosedNow == count, $"{poses.PosedNow} of {count} players are on the engine's poses while held still");
        foreach (var pc in pcs) pc.Baked.Unbake();
        for (int k = 0; k < at.Length; k++)
        {
            foreach (var pc in pcs) { pc.Anim.Play(pc.Anim.AssignedAnimation, 0); pc.Anim.Seek(at[k], true); pc.Anim.Pause(); }
            var (a, b) = await Two(shot == null ? null : $"{shot}-{k}-skeleton.png");
            Alike($"at {at[k]:F1} s", none, a, b, posed[k]);
        }
        layer.ProcessMode = ProcessModeEnum.Inherit;
    }

    /// <summary>The skeleton route's two pictures against the posed route's two: what covers <paramref name="none"/> is the same.</summary>
    void Alike(string when, byte[] none, byte[] a, byte[] b, (byte[], byte[]) posed)
    {
        var (x, y) = posed;
        int covered = 0, moving = 0, over = 0, worst = 0;
        for (int i = 0; i < a.Length; i += 3)
        {
            if (Far(a, none, i) <= PictureStep && Far(x, none, i) <= PictureStep) continue;
            covered++;
            if (Far(a, b, i) > 2 || Far(x, y, i) > 2) { moving++; continue; }
            int d = Far(a, x, i);
            worst = Math.Max(worst, d);
            if (d > PictureStep) over++;
        }
        GD.Print($"pose picture: {when} {covered} pixels covered, {moving} moving, {over} differ, worst {worst}");
        Check(covered > 5000, $"{when}: only {covered} pixels show the players");
        Check(moving < covered / 4, $"{when}: {moving} of {covered} pixels do not hold still");
        Check(over <= covered * PictureOver, $"{when}: {over} of {covered} pixels differ between the routes");
    }

    /// <summary>The same of players on mounts (res://tests/remote_ride_picture.tscn): both on the engine's poses, then both on
    /// their skeletons, held still standing and running at samples the skeleton's keys have (30 a second). Both are drawn
    /// at two times in the same pose: what differs between those moves by itself (an effect that flies around) and is left out.</summary>
    async Task RidePictures()
    {
        string shot = System.Environment.GetEnvironmentVariable("MS2_ENTRY_SHOT");
        layer.PetAdded = _ => { };
        for (int i = 0; i < 120; i++) await Frame();
        var (none, _) = await Two();
        var rows = RideRows(int.TryParse(System.Environment.GetEnvironmentVariable("MS2_POSE_FROM"), out int from) ? from + 20 : 20).TakeLast(20).ToList();
        var g = new List<Pc>();
        foreach (var p in Group(rows.Count)) { p.User.Ride = null; p.User.User.Gender = 1; g.Add(new Pc(p.User, null)); }
        await Pass("riders", g, () => g.ForEach(Send), false, true);
        var pictures = new List<(byte[], byte[])>[] { new(), new(), new(), new() };
        var acts = new[] { ("IDLE", 0.7), ("RUN", 0.2), ("RUN", 0.4) };
        for (int pass = 0; pass < 4; pass++)
        {
            int route = pass >= 2 ? 1 : 0;
            Settings.NativeNpcPoses = route == 0;
            for (int i = 0; pass % 2 == 0 && i < g.Count; i++) { layer.OnRide(Off(g[i].User.ObjectId)); layer.OnRide(On(g[i].User.ObjectId, rows[i])); }
            for (int i = 0; i < 1500 && (layer.HeldRides > 0 || layer.Poses is { Settled: false }); i++) await Frame();
            for (int i = 0; i < 90; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);   // landed
            var pcs = g.Select(p => layer.PcOf(p.User.ObjectId)).ToList();
            int riding = pcs.Count(p => p.Ridee != null), posedMounts = pcs.Count(p => p.Ridee?.Mount.Posed == true);
            GD.Print($"pose picture: {riding} players ride, {posedMounts} mounts and {layer.Poses?.PosedNow} players on the engine's poses");
            Check(riding == g.Count, $"{riding} of {g.Count} players ride");
            if (route == 0) Check(posedMounts == g.Count && layer.Poses?.PosedNow == g.Count, $"{posedMounts} mounts, {layer.Poses?.PosedNow} players of {g.Count} are on the engine's poses");
            else Check(posedMounts == 0, $"{posedMounts} mounts are posed with the setting off");
            layer.ProcessMode = ProcessModeEnum.Disabled;
            if (route == 1) foreach (var pc in pcs) pc.Baked?.Unbake();
            foreach (var (act, t) in acts)
            {
                foreach (var pc in pcs)
                {
                    var m = pc.Ridee.Mount;
                    m.Play(act, true);
                    m.Anim.Play(m.Anim.AssignedAnimation, 0); m.Anim.Seek(t, true); m.Anim.Pause();
                    if (route == 0) { m.Begun(m.Current, 0); m.Follow(); }
                    pc.Anim.Play(pc.Anim.AssignedAnimation, 0); pc.Anim.Seek(t, true); pc.Anim.Pause();
                    RemoteLayer.TickRide(pc, pc.Visual, pc.Ridee, 0);
                    if (route == 0) { pc.Baked.MirrorDue = true; pc.Baked.MirrorFade = 0; }
                }
                if (route == 0) layer.Poses._Process(0);
                pictures[pass].Add(await Two(shot == null ? null : $"{shot}-{pictures[pass].Count}-{(pass switch { 0 => "posed", 1 => "again", 2 => "skeleton", _ => "skeleton-again" })}.png"));
            }
            layer.ProcessMode = ProcessModeEnum.Inherit;
        }
        Settings.NativeNpcPoses = true;
        for (int k = 0; k < acts.Length; k++) Alike($"{acts[k].Item1} at {acts[k].Item2} s", none, pictures[2][k].Item1, pictures[3][k].Item1, (pictures[0][k].Item1, pictures[1][k].Item1));
    }

    const int PictureStep = 24;
    const double PictureOver = 0.005;

    static int Far(byte[] a, byte[] b, int i) => Math.Max(Math.Abs(a[i] - b[i]), Math.Max(Math.Abs(a[i + 1] - b[i + 1]), Math.Abs(a[i + 2] - b[i + 2])));

    /// <summary>Two pictures of the still scene, some frames apart (RGB bytes).</summary>
    async Task<(byte[], byte[])> Two(string file = null)
    {
        for (int i = 0; i < 5; i++) await Frame();
        var a = await Picture(file);
        for (int i = 0; i < 7; i++) await Frame();
        return (a, await Picture(null));
    }

    async Task<byte[]> Picture(string file)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var img = GetViewport().GetTexture().GetImage();
        if (file != null) img.SavePng(file);
        img.Convert(Image.Format.Rgb8);
        return img.GetData();
    }
}
