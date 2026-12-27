using System.Reflection;
using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// The film of a drawn coupon beside its movie (res://tests/random_coupon_look.tscn): the offline HUD opens the same coupon in both
/// forms, one clock steps them, and pictures of the same frame are compared: the card coming, turning, standing with its button, and
/// leaving. <c>-- --out DIR</c> gets a picture per case (the movie's, ours, the difference), <c>--only a,b</c> takes the cases whose name
/// starts so, <c>--allow PERCENT</c> says how much of a picture may differ clearly (1). Quits with 1 when more does, when
/// the button or the end of the film comes in another frame, or when a film that stands is drawn again. The Korean version has the movie;
/// for another one there is nothing to compare, which is said.
/// </summary>
public partial class RandomCouponLookCheck : Node
{
    public override void _Ready()
    {
        GetTree().Root.Size = new Vector2I(1280, 720);
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new RandomCouponLookDriver());
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

public partial class RandomCouponLookDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    /// <summary>Three frames of the movie are 50 ms, so pictures at a multiple of three stand at a whole one.</summary>
    const double Frame = 50.0 / 3;
    static readonly Color Back = new(0.45f, 0.55f, 0.4f);
    readonly ulong startMs = Time.GetTicksMsec();
    HudScene hud;
    double tick = 1_000_000;
    int wait, failures;
    bool started;

    T Get<T>(string name) where T : class => typeof(HudScene).GetField(name, Private)?.GetValue(hud) as T;
    static string Arg(string name) => OS.GetCmdlineUserArgs().SkipWhile(a => a != name).Skip(1).FirstOrDefault();
    static void Say(string s) => GD.Print("random coupon look: " + s);
    void Fail(string what) { failures++; Say("FAIL " + what); }
    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    public override void _Process(double delta)
    {
        if (Time.GetTicksMsec() - startMs > 600_000) { Fail("timed out"); GetTree().Quit(1); SetProcess(false); return; }
        if (started || GetTree().CurrentScene is not HudScene h || !Field.LoadComplete || ++wait < 30) return;
        hud = h;
        started = true;
        _ = Guarded();
    }

    async Task Guarded()
    {
        try { await Run(); }
        catch (Exception e) { Fail(e.ToString()); }
        Say($"{(failures == 0 ? "PASS" : "FAIL")} ({failures} failure(s))");
        GetTree().Quit(failures == 0 ? 0 : 1);
    }

    MovieDialog Dialog => Get<MovieDialog>("randomCouponMovie");
    RandomCouponController Coupon => Get<RandomCouponController>("randomCoupon");

    void Open(bool classic, int mode, int number, int kind)
    {
        Settings.OriginalInventory = classic;
        // the film begins when it loads, so its clock has to stand still by then
        hud.OpenRandomCoupon(mode, number, kind, "2026-12-31 23:59");
        Dialog.View.AutoPlay = false;
        Dialog.Player.Clock = () => tick;
        Coupon.TickMs = () => (uint)Math.Round(tick);
        if (Coupon.PartHost == null != classic) Fail($"the mode did not change (original {classic})");
        Coupon.Film?.Start(mode == RandomCouponController.PaybackMode, (uint)number, kind, "2026-12-31 23:59");
    }

    void Step(int frames)
    {
        for (int i = 0; i < frames && Dialog is { } d; i++)
        {
            tick += Frame;
            Coupon.Process();
            if (Dialog != null) d.Player.Advance(Frame, 1);
        }
    }

    /// <summary>The rest of the interface blinks and changes by itself.</summary>
    void Alone()
    {
        var way = new HashSet<Node>();
        for (Node n = Dialog.View; n != null && n != hud; n = n.GetParent()) way.Add(n);
        foreach (var own in way)
            foreach (var n in own.GetParent().GetChildren())
                if (n is CanvasLayer layer) layer.Visible = way.Contains(n);
                else if (n is CanvasItem item && (item.Modulate.A > 0) != way.Contains(n)) item.Modulate = way.Contains(n) ? Colors.White : Colors.Transparent;
    }

    async Task<Image> Drawn()
    {
        Alone();
        await Frames(3);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var all = GetViewport().GetTexture().GetImage();
        all.Convert(Image.Format.Rgb8);
        return all;
    }

    /// <summary>From 1000 on: that many frames after the film began to leave.</summary>
    static readonly int[] whole = [3, 12, 30, 60, 90, 120, 150, 180, 210, 219, 225, 240, 270, 330, 345, 1003, 1012, 1024, 1039];

    async Task Case(string name, int mode, int number, int kind, params int[] at)
    {
        if (Arg("--only") is { } only && !only.Split(',').Any(name.StartsWith)) return;
        if (at.Length == 0) at = whole;
        var seen = new Image[2][];
        var told = new int[2, 2];
        for (int form = 0; form < 2; form++)
        {
            Open(form == 0, mode, number, kind);
            seen[form] = new Image[at.Length];
            int now = 0;
            void To(int frame)
            {
                for (; now < frame && Coupon != null; now++)
                {
                    Step(1);
                    if (told[form, 0] == 0 && Coupon is { ButtonShown: true }) told[form, 0] = now + 1;
                    if (Coupon == null) told[form, 1] = now + 1;
                }
            }
            for (int i = 0; i < at.Length; i++)
            {
                if (at[i] >= 1000 && now < 1000)
                {
                    Coupon.EscapeKey();
                    now = 1000;
                }
                To(at[i]);
                if (Coupon != null) seen[form][i] = await Drawn();
            }
            if (now >= 1000) To(1200);
            hud.GetType().GetMethod("CloseRandomCoupon", Private).Invoke(hud, null);
        }
        Say($"{name}: the button after {told[0, 0]} frames in the movie and {told[1, 0]} here, gone {told[0, 1] - 1000} and {told[1, 1] - 1000} after the press");
        if (Math.Abs(told[0, 0] - told[1, 0]) > 1 || Math.Abs(told[0, 1] - told[1, 1]) > 1) Fail($"{name}: the button or the end comes at another time");
        for (int i = 0; i < at.Length; i++) Judge($"{name}-{(at[i] < 1000 ? "in" : "out")}{at[i] % 1000:000}", seen[0][i], seen[1][i], at[i] == 210 ? 2 : 1);
    }

    /// <param name="allow">The percent that may differ: while the number lights up it is added to the card here, as the movie's file has it,
    /// and written plainly by the view of the movies.</param>
    void Judge(string name, Image movie, Image ours, double allow)
    {
        if (movie == null || ours == null) { if (movie != ours) Fail($"{name}: only {(movie == null ? "ours" : "the movie")} shows"); return; }
        if (double.TryParse(Arg("--allow"), out double n)) allow = n;
        byte[] p = movie.GetData(), q = ours.GetData(), d = new byte[p.Length];
        int apart = 0;
        for (int i = 0; i + 2 < p.Length; i += 3)
        {
            int most = 0;
            for (int k = i; k < i + 3; k++) { int by = Math.Abs(p[k] - q[k]); most = Math.Max(most, by); d[k] = (byte)Math.Min(255, by * 4); }
            if (most > 24) apart++;
        }
        double share = 300.0 * apart / p.Length;
        Say($"{name}: {share:0.00} % differ clearly");
        if (share > allow) Fail($"{name}: {share:0.00} % of the picture differs");
        if (Arg("--out") is not { } dir) return;
        var size = movie.GetSize();
        using var diff = Image.CreateFromData(size.X, size.Y, false, Image.Format.Rgb8, d);
        using var sheet = Image.CreateEmpty(size.X, size.Y * 3, false, Image.Format.Rgb8);
        var all = new Rect2I(Vector2I.Zero, size);
        sheet.BlitRect(movie, all, Vector2I.Zero);
        sheet.BlitRect(ours, all, new Vector2I(0, size.Y));
        sheet.BlitRect(diff, all, new Vector2I(0, size.Y * 2));
        sheet.SavePng($"{dir}/{name}.png");
    }

    /// <summary>A film that stands waits for its button and draws nothing.</summary>
    async Task Rests()
    {
        Open(false, RandomCouponController.PaybackMode, 100, 3);
        Step(400);
        await Frames(5);
        var film = Coupon.Film;
        film.TakeMarks();
        int drawn = 0;
        for (int i = 0; i < 60; i++) { Step(1); if (film.TakeMarks() != 0) drawn++; }
        Say($"a film that stands is drawn again in {drawn} of 60 frames");
        if (drawn > 0) Fail("a film that stands is drawn again");
        hud.GetType().GetMethod("CloseRandomCoupon", Private).Invoke(hud, null);
    }

    async Task Run()
    {
        if (Get<UiAssets>("assets").Packs.FindByFileName("Resource/Gfx", "uirandomcoupon.gfx") == null) { Say("this version has no such movie, nothing to compare"); return; }
        var ground = new CanvasLayer { Layer = 9 };
        AddChild(ground);
        ground.AddChild(new ColorRect { Color = Back, Size = new Vector2(8000, 5000), MouseFilter = Control.MouseFilterEnum.Ignore });
        bool original = Settings.OriginalInventory;
        await Case("payback3", RandomCouponController.PaybackMode, 1200, 3);
        await Case("sale3", 2, 50, 3);
        await Case("payback1", RandomCouponController.PaybackMode, 7, 1, 60, 150, 225, 345);
        await Case("sale2", 2, 5, 2, 60, 150, 225, 345);
        await Case("payback2", RandomCouponController.PaybackMode, 99, 2, 60, 150, 225, 345);
        await Case("sale1", 2, 100, 1, 60, 150, 225, 345);
        await Rests();
        Settings.OriginalInventory = original;
    }
}
