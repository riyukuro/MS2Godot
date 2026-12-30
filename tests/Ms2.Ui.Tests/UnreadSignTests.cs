using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>A gauge or an icon that is asked for while its pictures are still read (<see cref="UnreadSign"/>) is not lost: once they are
/// there it opens with what it would show by then.</summary>
public class UnreadSignTests
{
    sealed class Sign : IShieldSign, ITamingSign, IEffectBalloonSign
    {
        public readonly List<string> Did = new();
        public void SetVisible(bool on) => Did.Add(on ? "show" : "hide");
        public void SetUpper(bool upper) { }
        public int Open(long cur, long max) { Did.Add($"open {cur}/{max}"); return 100; }
        public float Open(long cur, long max, int rank) { Did.Add($"open {cur}/{max}"); return 100; }
        public void Open(string image) => Did.Add("open " + image);
        public void Defend(int width) => Did.Add("bar " + width);
        public void SetWidth(int width) => Did.Add("bar " + width);
        public int Width => 100;
        public void Close() => Did.Add("close");
        public void Place(float x, float y) => Did.Add($"at {x}");
        public void Free() { }
        public IEnumerable<string> Shown => Did.Where(d => d.StartsWith("open") || d.StartsWith("bar") || d.StartsWith("at"));
    }

    [Test]
    public void AShieldOpensWithWhatIsLeftOfIt()
    {
        var c = new ShieldBarController { Make = UnreadSign.New };
        var bar = c.BarOf(new ShieldBarController.Actor { ObjectId = 1 }, true);
        Assert.That(bar, Is.Not.Null);
        bar.Set(100, 100);
        bar.SetShown(true);
        c.Process(_ => (300, 200, 0));
        bar.Change(40, 100);
        c.Process(_ => (300, 200, 0));
        var sign = new Sign();
        c.Make = () => sign;
        c.Redraw();
        c.Process(_ => (300, 200, 0));
        Assert.That(sign.Shown, Is.EqualTo(new[] { "open 40/100", "at 250" }), "with its own width, not the one of what stood for it");
        bar.Change(20, 100);
        c.Process(_ => (300, 200, 0));
        Assert.That(sign.Did, Has.Member("bar 20"));
    }

    [Test]
    public void AShieldThatEndedMeanwhileStaysAway()
    {
        var c = new ShieldBarController { Make = UnreadSign.New };
        var bar = c.BarOf(new ShieldBarController.Actor { ObjectId = 1 }, true);
        bar.Set(100, 100);
        bar.SetShown(true);
        c.Process(_ => (300, 200, 0));
        bar.Stop();
        c.Process(_ => (300, 200, 0));
        var sign = new Sign();
        c.Make = () => sign;
        c.Redraw();
        c.Process(_ => (300, 200, 0));
        Assert.That(sign.Shown, Is.Empty);
    }

    [Test]
    public void ATamedPetsGaugeOpensAtItsPoint()
    {
        var c = new TamingBarController { Make = UnreadSign.New, SelfObjectId = () => 5, MaxPoint = 10000, ProgressiveLoading = false };
        var pet = new TamingBarController.Actor { ObjectId = 1 };
        c.SetKind(pet, 5);
        c.SetTamingPoint(pet, 2000);
        c.Process(_ => (300, 200, 0));
        c.SetTamingPoint(pet, 3000);
        c.Process(_ => (300, 200, 0));
        var sign = new Sign();
        c.Make = () => sign;
        c.Redraw();
        c.Process(_ => (300, 200, 0));
        Assert.That(sign.Did, Has.Member("open 3000/10000").And.Member("show"));
    }

    [Test]
    public void AnEffectsIconOpens()
    {
        var c = new BuffBalloonController { Make = UnreadSign.New, TickMs = () => 0 };
        var icon = c.BalloonOf(new BuffBalloonController.Actor { ObjectId = 1 });
        icon.Show(1, "a.png", 5000);
        c.Process(_ => (300, 200, 0));
        icon.Show(2, "b.png", 5000);
        c.Process(_ => (300, 200, 0));
        var sign = new Sign();
        c.Make = () => sign;
        c.Redraw();
        c.Process(_ => (300, 200, 0));
        Assert.That(sign.Did.Where(d => d.StartsWith("open")), Has.Exactly(1).Contains("b.png"));
    }
}
