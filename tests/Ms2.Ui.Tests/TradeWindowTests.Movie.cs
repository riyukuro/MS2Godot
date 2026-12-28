using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The trade window beside its movie, both over the same trade: what explains itself under the mouse, how the parts look and
/// what a press sends.</summary>
public partial class TradeWindowTests
{
    /// <summary>One of the two windows, with an item on each side; the mouse is the player's.</summary>
    sealed class Beside
    {
        public readonly Table T;
        readonly TradeWindowHost native;
        public Beside(bool movie)
        {
            T = new Table(movie);
            T.C.Book.Begin(9, "Partner", "");
            T.C.SetTradeSlotItem(false, 0, Offered(501));
            T.C.SetTradeSlotItem(true, 1, Offered(502));
            native = T.Stage as TradeWindowHost;
            Pass(60);
            T.Take();
        }

        public UiHost H => T.Host;
        public Player P => T.Host.Player;
        public TradeWindowHost Native => native;
        public AsDisplayObject Entity => (AsDisplayObject)H.Entity;
        public void Pass(int ticks) { for (int i = 0; i < ticks; i++) { P.Tick(); native?.Advance(1.0 / 60); } }
        public void Move(double x, double y) { for (int i = 1; i >= 0; i--) { P.MouseMove(Entity.x + x - i, Entity.y + y); Pass(2); } }
        public void Button(bool down) => P.MouseButton(down);
        public string Sent() => string.Join("; ", T.Take().Select(p => p.ToString()));
    }

    [Test, GameData]
    public void AHeldButtonExplainsItselfAsInTheMovie()
    {
        var (movie, own) = (new Beside(true), new Beside(false));
        HeldTooltips.AreTheMovies(movie.H, own.H, own.Native, TradeWindow.Width, TradeWindow.Height, delays: true);
    }

    [Test, GameData]
    public void TheButtonsLookAsTheMoviesDoUnderTheMouse()
    {
        var apart = new List<string>();
        foreach (var part in new[] { TradeSpot.Close, TradeSpot.Lock, TradeSpot.Confirm, TradeSpot.Cancel })
        {
            var b = TradeWindow.Box(part);
            var (movie, own) = (new Beside(true), new Beside(false));
            var (x, y) = (Math.Floor(b.X + b.Width / 2), Math.Floor(b.Y + b.Height / 2));
            int slow = part == TradeSpot.Cancel ? 10 : 1;
            var t = PartLooks.Walk(new(movie.Move, movie.Button, n => movie.Pass(n * slow), () => PartLooks.OfMovie(movie.H, b, 40)), x, y, 280, 30);
            var o = PartLooks.Walk(new(own.Move, own.Button, n => own.Pass(n * slow), () => own.Native.Window.LookOf(part)), x, y, 280, 30);
            // Cancel's picture plays a press to its end, also when the mouse has gone (PressPlay, drawn by the canvas): looked at after it
            if (part == TradeSpot.Cancel) foreach (var l in new[] { t, o }) l.RemoveAll(e => e.Step.StartsWith("held"));
            // the window sends one request for the lock and waits for the answer, the movie one with every click
            if (part == TradeSpot.Lock) foreach (var l in new[] { t, o }) l.RemoveRange(l.FindIndex(e => e.Step == "clicked"), l.Count - l.FindIndex(e => e.Step == "clicked"));
            if (PartLooks.Line(t) != PartLooks.Line(o)) apart.Add($"{part}:\n  movie  {PartLooks.Line(t)}\n  native {PartLooks.Line(o)}");
            if (part != TradeSpot.Lock && movie.Sent() is var s && own.Sent() is var so && s != so) apart.Add($"{part}: the movie sends {s}, the window {so}");
        }
        Assert.That(apart, Is.Empty, string.Join("\n", apart));
    }

    sealed class Mouse : ITooltipMovie
    {
        public uint Type;
        public void Call(string method, object[] args) { if (method == "fireCursorEvent") Type = (uint)args[0]; }
    }

    [Test, GameData, NonParallelizable]
    public void TheMouseIsATextCursorOverMyMesosAsInTheMovie()
    {
        var seen = new List<string>[2];
        try
        {
            foreach (bool movie in new[] { true, false })
            {
                var mouse = new Mouse();
                UiHost.MouseCursor = mouse;
                var b = new Beside(movie);
                var list = seen[movie ? 0 : 1] = new();
                void Over(string what, double x, double y) { b.Move(280, 30); b.Move(x, y); list.Add($"{what} {mouse.Type}"); }
                double y = TradeWindow.MesoY + TradeWindow.MesoHeight / 2;
                void All(string when)
                {
                    foreach (int at in new[] { 6, 60, 130, 250 }) { Over($"{when}, my mesos at {at}:", TradeWindow.MyX + at, y); Over($"{when}, the partner's at {at}:", TradeWindow.PartnerX + at, y); }
                    Over($"{when}, title bar:", 280, 20);
                    Over($"{when}, my item:", TradeWindow.MyX + 30, TradeWindow.RowsY + TradeWindow.RowStep + 30);
                }
                All("open");
                b.T.C.SetLatch(true, true);
                All("locked");
            }
        }
        finally { UiHost.MouseCursor = null; }
        Assert.That(seen[1], Is.EqualTo(seen[0]), string.Join("\n", seen[0].Zip(seen[1], (m, n) => m == n ? null : $"movie {m} | window {n}").OfType<string>()));
    }

    [Test, GameData]
    public void TheRowsAnswerWhileTheButtonIsHeldFromMyMesos()
    {
        var seen = new List<string>[2];
        foreach (bool movie in new[] { true, false })
        {
            var b = new Beside(movie);
            var list = seen[movie ? 0 : 1] = new();
            string shown = "none";
            var ext = b.P.External;
            b.P.External = (what, args) =>
            {
                if (what == "Tooltip") shown = args[0] is "createTooltip" ? "a tooltip" : "none";
                return ext(what, args);
            };
            void At(string what, double x, double y) { b.Move(x, y); b.Pass(30); list.Add($"{what}: {shown}"); }
            double my = TradeWindow.MyX + 30, partner = TradeWindow.PartnerX + 30, row = TradeWindow.RowsY + 30;
            b.Move(TradeWindow.MyX + 60, TradeWindow.MesoY + TradeWindow.MesoHeight / 2);
            b.Button(true);
            At("held, over my item", my, row + TradeWindow.RowStep);
            At("held, over an empty row", my, row + 3 * TradeWindow.RowStep);
            At("held, over the partner's item", partner, row);
            b.Button(false);
            b.Pass(30);
            list.Add($"let go: {shown}");
        }
        Assert.That(seen[0][0], Does.EndWith("a tooltip"), "the movie's own answer");
        Assert.That(seen[1], Is.EqualTo(seen[0]));
    }
}
