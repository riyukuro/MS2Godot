using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Pack;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>
/// Display check (res://tests/login_picture.tscn; args after `--`: --only NAME for one movie, --shot-dir DIR for its pictures): every moving
/// picture of the login screen as the graphics card plays it, against the movie's own clips put on the same frame: the same size, and the
/// same picture at frames of the opening, at its end and later, but for the colours the client adds (ColorMap), which those clips leave out. Quits with 0 when all are the same, else 1.
/// </summary>
public partial class LoginPictureCheck : Node
{
    readonly List<string> fails = new();
    static string Arg(string name) => OS.GetCmdlineUserArgs().SkipWhile(a => a != name).Skip(1).FirstOrDefault();

    void Check(bool ok, string what)
    {
        if (ok) return;
        fails.Add(what);
        GD.Print("login picture FAIL: " + what);
    }

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    public override void _Ready() => _ = RunAll();

    async Task RunAll()
    {
        try { await Run(); }
        catch (Exception e) { fails.Add(e.ToString()); GD.Print("login picture FAIL: " + e); }
        GD.Print(fails.Count == 0 ? "login picture: ok" : $"login picture: {fails.Count} failures");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    static readonly Vector2I Size = new(960, 600);

    async Task Run()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var assets = new UiAssets(packs);
        string only = Arg("--only"), shots = Arg("--shot-dir");
        if (shots != null) DirAccess.MakeDirRecursiveAbsolute(shots);
        var names = packs.List("Resource/Gfx").Select(e => Path.GetFileName(e)).Where(n => n.StartsWith("bg_", StringComparison.OrdinalIgnoreCase)
            && n.EndsWith(".gfx", StringComparison.OrdinalIgnoreCase) && n.Contains("login", StringComparison.OrdinalIgnoreCase)).Select(n => Path.GetFileNameWithoutExtension(n).ToLowerInvariant()).Distinct().Order().ToList();
        if (only != null) names.RemoveAll(n => n != only);
        Check(names.Count > (only == null ? 10 : 0), names.Count + " login pictures in the packs");
        var (left, right) = (Stage(), Stage());
        foreach (var name in names)
        {
            long from = System.Diagnostics.Stopwatch.GetTimestamp(), bytes = GC.GetTotalAllocatedBytes();
            var film = await Task.Run(() => NativePictures.FilmOf(assets, name));
            double ms = System.Diagnostics.Stopwatch.GetElapsedTime(from).TotalMilliseconds;
            Check(film.Broken == null, $"{name}: {film.Broken}");
            if (film.Broken != null) continue;
            var shown = new PictureFilmView(film, assets) { Tints = false };
            var movie = new UiMovie(assets, name).BuildRoot();
            var size = LoginBackground.Measured(movie);
            Check(size.Raw.DistanceTo(film.Size.Raw) < 0.1f && size.MSize.DistanceTo(film.Size.MSize) < 0.1f, $"{name}: size {film.Size}, the movie's {size}");
            LoginBackground.Fit(movie, Size, size);
            LoginBackground.Fit(shown, Size);
            Check(movie.Scale.IsEqualApprox(shown.Scale) && movie.Position.DistanceTo(shown.Position) < 0.05f, $"{name}: it lies at {shown.Position}, the movie at {movie.Position}");
            left.AddChild(movie);
            right.AddChild(shown);
            LoginBackground.Play(movie, true);
            foreach (var clip in movie.AllClips()) clip.SetProcess(false);
            var worst = (Mean: 0.0, Most: 0, Frame: 0);
            foreach (int frame in new[] { 0, 40, 95, 170, film.Frames - 1, film.Frames + 77, 1501 })
            {
                Pose(movie, frame, true);
                shown.Stand(frame);
                await Frames(3);
                var (a, b) = (left.GetTexture().GetImage(), right.GetTexture().GetImage());
                var (mean, most) = Apart(a, b);
                if (mean > worst.Mean) worst = (mean, most, frame);
                Check(mean < 0.6, $"{name} frame {frame}: {mean:0.00} of 255 apart, {most} at most");
                if (shots == null) continue;
                a.SavePng($"{shots}/{name}-{frame}-movie.png");
                b.SavePng($"{shots}/{name}-{frame}-film.png");
                shown.Tints = true;
                await Frames(3);
                right.GetTexture().GetImage().SavePng($"{shots}/{name}-{frame}-tinted.png");
                shown.Tints = false;
            }
            GD.Print($"login picture {name}: {film.Pictures} pictures in {film.Runs.Count} draws, {film.Frames} frames, {shown.Bytes / 1024} KB, laid out in {ms:0} ms; apart {worst.Mean:0.00} (most {worst.Most}) at frame {worst.Frame}");
            left.RemoveChild(movie);
            movie.Free();
            right.RemoveChild(shown);
            shown.Free();
        }
        await Plays(assets, names[0], right);
    }

    /// <summary>It goes on by itself, one frame of the movie for each sixtieth of a second.</summary>
    async Task Plays(UiAssets assets, string name, SubViewport stage)
    {
        var shown = new PictureFilmView(NativePictures.FilmOf(assets, name), assets);
        stage.AddChild(shown);
        shown.Play();
        await Frames(5);
        double at = shown.Clock;
        ulong from = Time.GetTicksUsec();
        await ToSignal(GetTree().CreateTimer(1), SceneTreeTimer.SignalName.Timeout);
        double went = shown.Clock - at, asked = (Time.GetTicksUsec() - from) / 1e6 * shown.Film.Fps;
        Check(Math.Abs(went - asked) < 8, $"{name} played {went:0} frames in the time of {asked:0}");
        Check(!shown.IsProcessing(), "the film runs code of ours");
        shown.Free();
    }

    SubViewport Stage()
    {
        var stage = new SubViewport { Size = Size, RenderTargetUpdateMode = SubViewport.UpdateMode.Always, TransparentBg = false, UseHdr2D = GetViewport().UseHdr2D };
        AddChild(stage);
        return stage;
    }

    /// <summary>The clips of the movie on the frame they have when their parent has played <paramref name="time"/> frames.</summary>
    static void Pose(MovieClipNode clip, int time, bool top = false)
    {
        bool once = clip.FrameScripts;
        int count = Math.Max(1, clip.FrameCount), frame = once ? Math.Min(time, count - 1) : time % count;
        clip.GotoFrame(frame);
        foreach (var c in clip.Children)
        {
            if (c.Name == "m_size") c.Node.Visible = false;
            if (c.Node is not MovieClipNode inner || frame < c.First || frame > c.Last) continue;
            Pose(inner, once || c.First == 0 && c.Last >= count - 1 ? time - c.First : frame - c.First);
        }
    }

    static (double Mean, int Most) Apart(Image a, Image b)
    {
        a.Convert(Image.Format.Rgb8);
        b.Convert(Image.Format.Rgb8);
        byte[] x = a.GetData(), y = b.GetData();
        long sum = 0;
        int most = 0;
        for (int i = 0; i < x.Length; i++)
        {
            int d = Math.Abs(x[i] - y[i]);
            sum += d;
            most = Math.Max(most, d);
        }
        return ((double)sum / x.Length, most);
    }
}
