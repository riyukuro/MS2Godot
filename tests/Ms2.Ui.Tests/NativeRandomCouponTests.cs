using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The film of a drawn coupon beside the movie's: the same controller, the same clock, the same presses; both come, stand, take
/// the mouse and leave at the same time (<see cref="NativeRandomCoupon"/>). Only the Korean version has it.</summary>
[DataFixture]
public class NativeRandomCouponTests
{
    sealed class Rig
    {
        public readonly RandomCouponController C;
        public readonly UiHost H;
        public readonly List<string> Got = new();
        public double Now = 100_000;
        public int Frames;

        public Rig(bool native, int mode, int kind, double w = 1920, double h = 1080)
        {
            var packs = TestData.Packs(DataSets.Dir());
            if (packs.FindByFileName("Resource/Gfx", "uirandomcoupon.gfx") == null) Assert.Ignore("this version draws no coupons");
            C = new RandomCouponController { TickMs = () => (uint)Now, PlaySound = s => Got.Add($"{Frames}: {s}"), ProductSelected = p => Got.Add($"{Frames}: shows {p}") };
            C.Hidden += () => Got.Add($"{Frames}: hidden");
            Player p;
            if (native) p = NativeRandomCoupon.NewHost(C).Player;
            else (_, p) = TestData.Movies(packs).Open(C.Movie, r => r.Budget = 400_000_000, C.Libraries);
            (p.StageW, p.StageH) = (w, h);
            H = new UiHost(p, C, HudTests.Model());
            C.SetProduct("it");
            Assert.That(H.Load(), Is.True);
            p.Clock = () => Now;
            C.SetPick(mode, 1250, kind, "2026-12-31");
        }

        public void Frame() { Now += 1000.0 / 60; H.Player.Tick(); C.Process(); Frames++; }
        public void Run(int n) { for (int i = 0; i < n; i++) Frame(); }
        public AsMovieClip Card => H.Child(C.Mode == RandomCouponController.PaybackMode ? "m_couponPayback" : "m_couponSale") as AsMovieClip;
        public (double, double) Middle => C.Film is { } f ? (f.X, f.Y) : (Card.x, Card.y);
        public void Click(double x, double y) => H.Player.Click(x, y);
    }

    [Test, GameData]
    public void ItRunsAsTheMovieDoes([Values(1, 2)] int mode, [Values(1, 2, 3)] int kind)
    {
        var (own, movie) = (new Rig(true, mode, kind), new Rig(false, mode, kind));
        for (int i = 0; i < 340; i++)
        {
            own.Frame(); movie.Frame();
            Assert.That(Math.Abs(own.C.Film.Frame - (movie.Card.currentFrame - 1)), Is.LessThanOrEqualTo(1), $"picture {i}");
            Assert.That(own.Middle, Is.EqualTo(movie.Middle));
        }
        Assert.That(own.C.Film.Frame, Is.EqualTo(NativeRandomCoupon.StillFrame));
        var (x, y) = own.Middle;
        foreach (var r in new[] { own, movie })
        {
            r.Click(20, 20); r.Click(x + 100, y + 100); r.Run(5);
            Assert.That(r.C.Showing, Is.True, "a press beside the button");
            r.Click(x + NativeRandomCoupon.ButtonX + 80, y + NativeRandomCoupon.ButtonY + 25);
            r.Run(80);
            Assert.That(r.C.Showing, Is.False);
        }
        Same(own, movie);
    }

    /// <summary>The same things were told, each at the same picture or the next.</summary>
    static void Same(Rig own, Rig movie)
    {
        static (int At, string What) Of(string s) => (int.Parse(s[..s.IndexOf(':')]), s[s.IndexOf(':')..]);
        var (a, b) = (own.Got.Select(Of).ToList(), movie.Got.Select(Of).ToList());
        Assert.That(a.Select(static x => x.What), Is.EqualTo(b.Select(static x => x.What)));
        for (int i = 0; i < a.Count; i++) Assert.That(Math.Abs(a[i].At - b[i].At), Is.LessThanOrEqualTo(2), a[i].What);
    }

    [Test, GameData]
    public void EscapeEndsItOnceItsButtonIsUp()
    {
        var (own, movie) = (new Rig(true, 1, 3), new Rig(false, 1, 3));
        foreach (var r in new[] { own, movie })
        {
            r.Run(100);
            Assert.That(r.C.EscapeKey(), Is.True, "the key is taken");
            r.Run(130);
            Assert.That((r.C.Showing, r.C.ButtonShown), Is.EqualTo((true, true)));
            r.C.EscapeKey(); r.C.EscapeKey();
            r.Run(70);
            Assert.That((r.C.Showing, r.C.KeysHeld), Is.EqualTo((false, false)));
        }
        Same(own, movie);
    }

    [Test, GameData]
    public void TheMiddleFollowsTheStage([Values(1280, 1920, 3120)] int w)
    {
        var (own, movie) = (new Rig(true, 2, 1, w, 720), new Rig(false, 2, 1, w, 720));
        own.Run(3); movie.Run(3);
        Assert.That(own.Middle, Is.EqualTo(movie.Middle));
    }

    [Test, GameData]
    public void NothingRunsWhileItStands()
    {
        var r = new Rig(true, 1, 3);
        r.Run(340);
        var f = r.C.Film;
        f.TakeMarks(); f.Drawn();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 600; i++) { r.Now += 17; r.C.Process(); }
        Assert.That((f.Dirty, GC.GetAllocatedBytesForCurrentThread() - before), Is.EqualTo((false, 0L)));
    }

    /// <summary>A pause of the display is caught up by no more than the movie does.</summary>
    [Test, GameData]
    public void ALongPictureDoesNotSkipIt()
    {
        var r = new Rig(true, 1, 1);
        r.Run(10);
        int at = r.C.Film.Frame;
        r.Now += 5000; r.C.Process();
        Assert.That(r.C.Film.Frame - at, Is.InRange(1, 4));
    }

    /// <summary>The film leaves only by a press after the button has come, and only once.</summary>
    [Test, GameData]
    public void TheFilmLeavesOnceAndNotBeforeItsButton()
    {
        var r = new Rig(true, RandomCouponController.PaybackMode, 1);
        var film = r.C.Film;
        while (film.Frame < 100) r.Frame();
        film.Leave();
        Assert.That((film.Frame, film.Leaving), Is.EqualTo((100, false)));
        while (film.Frame < NativeRandomCoupon.ReadyFrame - 1) r.Frame();
        film.Leave();
        Assert.That((film.Frame, film.Leaving), Is.EqualTo((NativeRandomCoupon.ReadyFrame - 1, false)), "the button is still coming");
        while (film.Frame < NativeRandomCoupon.ReadyFrame) r.Frame();
        film.Leave();
        Assert.That((film.Frame, film.Leaving), Is.EqualTo((NativeRandomCoupon.LeaveFrame, true)));
        r.Run(10);
        int at = film.Frame;
        Assert.That(at, Is.GreaterThan(NativeRandomCoupon.LeaveFrame));
        film.Leave();
        Assert.That(film.Frame, Is.EqualTo(at), "a second press does not start the leaving anew");
    }
}
