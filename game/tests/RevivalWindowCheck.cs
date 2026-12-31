using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Avm2;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>Display check (res://tests/revival_window.tscn, args as <see cref="WindowDriver"/>): the dialog a dead player picks the way back in, and
/// the countdown to the revive that comes by itself, over a HudScene without a session.</summary>
public partial class RevivalWindowCheck : Node
{
    public override void _Ready() => WindowDriver.Start(this, new RevivalWindowDriver { Name = "RevivalWindowDriver" }, "1280x720");
}

/// <summary>A death without a server: what the field, the bag and the rules allow is the check's.</summary>
public abstract partial class RevivalDriver : WindowDriver
{
    protected readonly List<IOutPacket> Sent = new();
    protected MovieDialog Movie => Field<MovieDialog>("revivalMovie");
    protected MovieDialog Countdown => Field<MovieDialog>("autoReviveMovie");
    protected RevivalDialogController Dialog => Field<RevivalDialogController>("revival");
    protected AutoReviveCountDownController Auto => Field<AutoReviveCountDownController>("autoRevive");
    protected bool Blocked, Coupon, NoMerat;
    protected int Left = 3, ReturnTo = 2000062;

    /// <summary>The meso way (3 a day are left), the same where the free way ends on this map, the merat way (none is left), or the free one alone.</summary>
    protected void Meso() => (Blocked, Coupon, NoMerat, Left, ReturnTo) = (false, false, false, 3, 2000062);
    protected void Here() => (Blocked, Coupon, NoMerat, Left, ReturnTo) = (false, false, false, 3, 2000001);
    protected void Merat() => (Blocked, Coupon, NoMerat, Left, ReturnTo) = (false, false, false, 0, 2000062);
    protected void WithCoupon() => (Blocked, Coupon, NoMerat, Left, ReturnTo) = (false, true, false, 0, 2000062);
    protected void FreeOnly() => (Blocked, Coupon, NoMerat, Left, ReturnTo) = (true, false, true, 0, 2000001);

    protected void Open(Action how)
    {
        how();
        Sent.Clear();
        SetField("ownPlayerDead", (Func<bool>)(() => true));
        var c = new RevivalDialogController();
        var e = c.Env;
        e.FieldId = () => 2000001;
        e.FieldName = id => Field<UiModel>("hudModel").Tables.MapName(id);
        e.Field = () => new RevivalField(ReturnTo, 1, false, false);
        e.RevivalBlocked = () => Blocked;
        e.HasCoupon = () => Coupon;
        e.MesoRevivalRemaining = () => Left;
        e.MeratRevivalOff = () => NoMerat;
        e.Level = () => 60;
        e.Meso = () => 10_000_000;
        e.Send = Sent.Add;
        Call("ShowRevival", c);
    }

    /// <summary>What the loading screen reads ahead holds the class of an open window: the engine described it there, not in the frame of the death.</summary>
    protected void HeldAhead(MovieDialog movie)
    {
        var node = (Node)movie.View.Native;
        Check(ScriptsAhead.Kept.Contains(node.GetScript().As<Resource>()), $"the class of the {node.GetType().Name} was read ahead");
    }

    protected void Went(string what, params IOutPacket[] wanted) =>
        Check(Sent.SequenceEqual(wanted), $"{what}: {string.Join("; ", Sent)}, not {string.Join<IOutPacket>("; ", wanted)}");

    /// <summary>The option that brings the original dialog, with the dialog and the countdown open.</summary>
    protected async Task Switch()
    {
        string message = Dialog.DeathMessage;
        foreach (bool original in new[] { true, false })
        {
            Settings.OriginalInventory = original;
            Call("ShowNativeParts");
            await Seconds(1);
            Check(RevivalOpen && Dialog.Native == null == original, "the option changes the open dialog at once");
            Check(Auto.Native == null == original, "and the countdown");
            Check(Dialog.DeathMessage == message, "with its message");
            await Shot("switched");
        }
    }

    /// <summary>A picture of the countdown with the second it shows. A busy PC's frames are longer than the seconds, so the check waits by the clock.</summary>
    protected async Task ShotAt(string name, uint second = 0)
    {
        if (second > 0) Check(await Until(() => Auto.RemainSeconds <= second, 15), $"{second} seconds are left");
        GD.Print($"   {name}: {Auto.RemainSeconds} seconds are left");
        await Shot(name);
    }

    protected bool RevivalOpen => Dialog is { IsClosed: false } && Movie != null;
}

public partial class RevivalWindowDriver : RevivalDriver
{
    protected override string Title => "revival window";
    RevivalWindow Win => Dialog.Native as RevivalWindow;

    void Say(string what, MovieDialog m)
    {
        var h = m.Host;
        GD.Print(FormattableString.Invariant($"   {what}: stage {h.Player.StageW}x{h.Player.StageH}, at {Rt.ToNumber(h.Get(h.Entity, "x")):0.##},{Rt.ToNumber(h.Get(h.Entity, "y")):0.##}"));
    }

    protected override async Task Walk()
    {
        bool native = !Settings.OriginalInventory;
        Quiet();
        if (native) DescribedAhead();
        await Cost(() => Open(Meso), () => Dialog.Close());
        await LeavesNothing("revival", () => { Open(Meso); return Dialog; }, () => Dialog.Close());
        await LeavesNothing("countdown", () => { Call("OpenAutoRevive", 9000); return Auto; }, () => Auto.Close());
        foreach (var (name, how) in new (string, Action)[] { ("meso", Meso), ("merat", Merat), ("coupon", WithCoupon), ("free", FreeOnly) })
        {
            Open(how);
            Check(Dialog.Native != null == native, "the dialog is the chosen one");
            await Away();
            await Seconds(0.6);
            Say(name, Movie);
            await Shot(name);
            if (native) HeldAhead(Movie);
            if (native) await Align();
            Dialog.Close();
            await Seconds(0.2);
        }
        await Cost(() => Call("OpenAutoRevive", 12000), () => Auto.Close());
        Call("OpenAutoRevive", 12000);
        Check(Auto.Native != null == native, "the countdown is the chosen one");
        await Seconds(0.5);
        Say("countdown", Countdown);
        if (native) HeldAhead(Countdown);
        await ShotAt("countdown 11", 11);
        await ShotAt("countdown 8", 8);
        await Seconds(0.4);
        await ShotAt("countdown 8 settled");
        await ShotAt("countdown 3", 3);
        Auto.Close();
        await Seconds(0.2);
        if (!native) return;
        await Presses();
        Open(Meso);
        Call("OpenAutoRevive", 120000);
        await Seconds(0.8);
        await Rests((Node)Movie.View.Native, () => ((IDrawn)Win).Dirty);
        await Rests((Node)Countdown.View.Native, () => ((AutoReviveHost)Auto.Native).Bar.Dirty);
        await Switch();
        Auto.Close();
        SetField("ownPlayerDead", (Func<bool>)(() => false));
        Check(await Until(() => !RevivalOpen), "alive again, the dialog goes");
    }

    /// <summary>The first canvas of a session behind the loading screen's work allocates no more than any other.</summary>
    void DescribedAhead()
    {
        foreach (var _ in ScriptsAhead.Steps(false)) { }
        var assets = Field<UiAssets>("assets");
        var art = NativeWindowArt.Finish(NativeWindowArt.Start(assets, RevivalCanvas.Movie, RevivalCanvas.Ask), assets, RevivalCanvas.Movie, RevivalCanvas.Ask);
        for (int i = 0; i < 2; i++)
        {
            var host = new RevivalWindowHost(new RevivalDialogController());
            long before = GC.GetAllocatedBytesForCurrentThread();
            var canvas = new RevivalCanvas(host, assets, art, _ => null, _ => { });
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            canvas.Free();
            Check(bytes < 32 << 10, $"canvas {i + 1} of the revival window: {bytes} B");
        }
    }

    protected override async Task Looks()
    {
        Quiet();
        foreach (var (name, how) in new (string, Action)[] { ("meso", Meso), ("coupon", WithCoupon) })
        {
            Open(how);
            await Away();
            await Seconds(0.6);
            await Shot(name);
            await Align();
            Dialog.Close();
            await Seconds(0.2);
        }
        Call("OpenAutoRevive", 9000);
        await Seconds(0.8);
        await ShotAt("countdown");
        Auto.Close();
    }

    Vector2 Button(int button) => At(Movie, Win.ButtonBox(button));

    async Task Presses()
    {
        Open(Meso);
        await Seconds(0.5);
        await Move(Button(1));
        await Seconds(0.3);
        await Shot("marked");
        await Click(Button(1), 2);
        Check(MessageBoxQueue.Current() != null, "a way back to another map asks first");
        Went("and a double click sends nothing");
        await Press(Key.Escape);
        await Seconds(0.4);
        Check(MessageBoxQueue.IsIdle, "Escape is no");
        Went("and sends nothing");
        await Click(Button(1));
        await Seconds(0.5);
        await Press(Key.Enter);
        await Press(Key.Enter);
        await Seconds(0.4);
        Went("yes is one way back", new RevivalRequest(0));
        await Away();
        await Seconds(0.3);
        await Shot("waits");
        await Click(Button(2));
        Went("the other button waits too", new RevivalRequest(0));
        Dialog.Close();
        Open(Here);
        await Seconds(0.5);
        await Click(Button(1), 2);
        Went("a double click is one way back", new RevivalRequest(0));
        await Until(() => false, 2.2);
        await Click(Button(1));
        Went("without an answer it can be asked again", new RevivalRequest(0), new RevivalRequest(0));
        Dialog.Close();
        Open(Meso);
        await Seconds(0.5);
        await Click(Button(2), 3);
        Went("three clicks pay once", new RevivalRequest(2));
        var was = At(Movie, 0, 0);
        await Drag(At(Movie, 30, 40), new Vector2(60, 30));
        var now = At(Movie, 0, 0);
        Check((now - was - new Vector2(60, 30)).Length() < 3, $"its ground drags it: {was} to {now}");
        Dialog.Close();
        Open(Merat);
        await Seconds(0.5);
        await Click(Button(2), 2);
        await Seconds(0.5);
        Check(MessageBoxQueue.Current() != null, "merat asks first");
        Went("and a double click pays nothing");
        await Shot("asks");
        await Press(Key.Escape);
        await Seconds(0.4);
        Check(MessageBoxQueue.IsIdle, "Escape is no");
        Went("and pays nothing");
        await Click(Button(2));
        await Seconds(0.5);
        await Press(Key.Enter);
        await Press(Key.Enter);
        await Seconds(0.4);
        Went("yes pays once", new RevivalRequest(1));
        Dialog.Close();
        Open(WithCoupon);
        await Seconds(0.5);
        bool had = Win.CouponOn;
        await Click(At(Movie, Win.CouponBox));
        Check(Win.CouponOn != had && Dialog.CouponSelected != had, "a click turns the coupon");
        await Click(At(Movie, Win.CouponBox));
        await Click(Button(2), 2);
        Went("one coupon", new RevivalRequest(1, true));
        Dialog.Close();
        await Seconds(0.3);
    }

    async Task Drag(Vector2 from, Vector2 by)
    {
        await Move(from);
        await Seconds(0.3);     // the display's own word of the move, without a button, would end the drag
        Input(from, true);
        await Frames(2);
        for (int i = 1; i <= 4; i++) { await MoveHeld(from + by * i / 4); await Frames(2); }
        Input(from + by, false);
        await Seconds(0.3);
    }

    /// <summary>By the engine's input, not by the viewport's: a dragged window asks whether the button is still down.</summary>
    static void Input(Vector2 at, bool down) => Godot.Input.ParseInputEvent(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = down, ButtonMask = down ? MouseButtonMask.Left : 0 });
    async Task MoveHeld(Vector2 at)
    {
        Godot.Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at, ButtonMask = MouseButtonMask.Left });
        await Frames(1);
    }

    /// <summary>The words stand in the middle of the dialog and of their buttons, and inside them.</summary>
    async Task Align()
    {
        int before = Fails;
        var (ink, near) = await Drawn(Movie);
        for (int i = 1; i <= (Win.Paid ? 2 : 1); i++)
        {
            var (x, y, w, h) = Win.ButtonBox(i);
            var b = ink("button " + i, x + 6, y + 8, w - 12, h - 16, 60);
            Same($"button {i}, middle", b.GetCenter().X, x + w / 2, near + 1);
            Same($"button {i}, line", b.GetCenter().Y, y + h / 2, near + 3);
            Check(b.Position.X >= x + 7 && b.End.X <= x + w - 7, $"button {i}: the words are wider than it");
        }
        var title = ink("title", RevivalWindow.TextX, RevivalWindow.TitleY, 337, 26, 60);
        double empty = Field<UiAssets>("assets").Str(Win.Dark ? RevivalState.DarkTitleKey : RevivalState.TitleKey).Trim().EndsWith('\u3002') ? 18 / 4.0 : 0;       // a full stop of a whole letter's width is ink in its left half only
        Same("title, middle", title.GetCenter().X + empty, RevivalWindow.Width / 2, near + 1.5);
        var text = ink("message", RevivalWindow.TextX, RevivalWindow.MessageY, 337, Win.MessageHeight, 60);
        // a line that ends in such a stop or comma stands up to a quarter of a letter further left than its ink says
        double shift = Win.Message.AsSpan().IndexOfAny('\u3001', '\u3002') >= 0 ? 18 * Settings.TextSize / 100.0 / 4 : 0, off = RevivalWindow.Width / 2 - text.GetCenter().X;
        Same("message, middle", text.GetCenter().X + Math.Clamp(off, 0, shift), RevivalWindow.Width / 2, near + 2);
        Check(text.End.Y <= RevivalWindow.MessageY + Win.MessageHeight + 0.5, "the message ends over the coupon's line");
        GD.Print($"   align: {Fails - before} faults");
    }
}
