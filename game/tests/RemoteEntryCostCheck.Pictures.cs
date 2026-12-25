using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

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
        layer.ProcessMode = ProcessModeEnum.Disabled;
        var pcs = g.Select(p => layer.PcOf(p.User.ObjectId)).ToList();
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
            var (x, y) = posed[k];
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
            GD.Print($"pose picture: at {at[k]:F1} s {covered} pixels covered, {moving} moving, {over} differ, worst {worst}");
            Check(covered > 5000, $"at {at[k]:F1} s: only {covered} pixels show the players");
            Check(moving < covered / 4, $"at {at[k]:F1} s: {moving} of {covered} pixels do not hold still");
            Check(over <= covered * PictureOver, $"at {at[k]:F1} s: {over} of {covered} pixels differ between the routes");
        }
        layer.ProcessMode = ProcessModeEnum.Inherit;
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
