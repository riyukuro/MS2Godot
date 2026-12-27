using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The friends window beside its movie, both over the same players: what explains itself under the mouse, and how the parts look.</summary>
[DataFixture]
public partial class CommunityWindowMovieTests
{
    /// <summary>One of the two windows.</summary>
    sealed class Friends
    {
        public CommunityController C;
        public Player P;
        public UiHost H;
        public CommunityWindowHost Native;
        public readonly List<string> Sent = [];
        public AsDisplayObject Entity => (AsDisplayObject)H.Entity;

        public static Friends Open(bool native, int tab)
        {
            var packs = TestData.Packs(DataSets.Dir());
            bool homes = LobbyFeatures.LocaleOf(packs) != "NA";
            var strings = Ms2.Formats.World.GameStrings.FlashTable(packs, "en", LobbyFeatures.LocaleOf(packs));
            var book = new BuddyBook { Common = id => $"#{id:x}" };
            for (int kind = 1; kind <= 3; kind++)
                for (int i = 0; i < 8; i++)
                    book.Add(new BuddyInfo
                    {
                        Id = kind * 100 + 100 + i + 1, CharacterId = kind * 1000 + i + 1, AccountId = kind * 1000 + i + 1, Name = "Player" + kind + i, Level = 10 + i, JobCode = 10,
                        Received = kind == 2, Blocked = kind == 3, Waiting = kind == 1 && i == 1, Online = kind == 1 && i != 3, Message = kind == 2 ? "Hi" : "",
                        Memo = kind == 3 && i != 1 ? "Bad words" : "", HomeMapId = i % 2 == 0 ? 62000000 : 0, HomePlot = 12, HomeName = "The house", Trophy = (i * 100, i * 20, i * 3),
                    });
            var f = new Friends();
            f.C = new CommunityController(book)
            {
                Common = id => $"#{id:x}", ShowBox = _ => { }, JobName = _ => "Knight", MapName = _ => "Tria", SelfCharacterId = () => 1, IsPartyMember = id => id is 7001 or 1003,
                NearbyPlayers = () => Enumerable.Range(0, 8).Select(i => new NearbyPlayer(i == 3 ? 1001 : 7000 + i, "Nearby" + i, "", 50 + i, 10, i % 2 == 0 ? "The house" : "", "", (i * 50, i * 7, i))),
                Send = p => f.Sent.Add(p.ToString()),
            };
            if (native) { f.Native = new CommunityWindowHost(f.C, homes); f.P = f.Native.Player; }
            else (_, f.P) = TestData.Movies(packs).Open(f.C.Movie, r => r.Budget = 200_000_000);
            (f.P.StageW, f.P.StageH) = (1920, 1080);
            f.P.Translate = k => strings.TryGetValue(k, out var v) ? v : k;
            f.H = new UiHost(f.P, f.C, new UiModel(GameTables.Shared(packs, "en"))) { ClientStageW = 1920, ClientStageH = 1080 };
            f.C.SetTab(tab);
            Assert.That(f.H.Load(), Is.True);
            f.Pass(60);
            if (native) for (int i = 0; i < CommunityWindow.ShownRows; i++) f.Native.Window.PlaceMarks(i, 80, 100);
            return f;
        }

        public void Pass(int ticks) { for (int i = 0; i < ticks; i++) { P.Tick(); Native?.Advance(1.0 / 60); } }
        public void Move(double x, double y) { for (int i = 1; i >= 0; i--) { P.MouseMove(Entity.x + x - i, Entity.y + y); Pass(2); } }
        public void Click(double x, double y) { Move(x, y); P.MouseButton(true); Pass(2); P.MouseButton(false); Pass(25); }
    }

    static readonly int[] Tabs = { CommunityModel.Nearby, CommunityModel.Friends, CommunityModel.Requests, CommunityModel.Blocked };

    [Test, GameData]
    public void AHeldButtonExplainsItselfAsInTheMovie([ValueSource(nameof(Tabs))] int tab)
    {
        var (movie, own) = (Friends.Open(false, tab), Friends.Open(true, tab));
        HeldTooltips.AreTheMovies(movie.H, own.H, own.Native, own.Native.Window.Width, 560);
    }

    static readonly CommunityPart[] Looking =
    {
        CommunityPart.Close, CommunityPart.Add, CommunityPart.Tab, CommunityPart.Visit, CommunityPart.Cancel, CommunityPart.Accept, CommunityPart.Decline,
        CommunityPart.ScrollUp, CommunityPart.ScrollDown, CommunityPart.ScrollThumb,
    };

    [Test, GameData]
    public void ThePartsLookAsTheMoviesDoUnderTheMouse([ValueSource(nameof(Tabs))] int tab)
    {
        var w = Friends.Open(true, tab).Native.Window;
        var places = new Dictionary<CommunityHit, (double X, double Y, double Width, double Height)>();
        for (double y = 5; y < 835; y += 5)
            for (double x = 5; x < w.Width; x += 5)
                if (w.HitTest(x, y) is var h && Looking.Contains(h.Part) && h.Index < 3 + (h.Part == CommunityPart.Tab ? 2 : 0))
                    places[h] = !places.TryGetValue(h, out var b) ? (x, y, 0, 0) : (Math.Min(b.X, x), b.Y, Math.Max(b.X + b.Width, x) - Math.Min(b.X, x), y - b.Y);
        var apart = new List<string>();
        foreach (var (hit, b) in places)
        {
            var (movie, own) = (Friends.Open(false, tab), Friends.Open(true, tab));
            var box = (b.X - 3, b.Y - 3, b.Width + 6, b.Height + 6);
            double x = Math.Floor(b.X + b.Width / 2), y = Math.Floor(b.Y + b.Height / 2);
            var theirs = PartLooks.Walk(new(movie.Move, d => movie.P.MouseButton(d), movie.Pass, () => PartLooks.OfMovie(movie.H, box)), x, y, 300, 120);
            var ours = PartLooks.Walk(new(own.Move, d => own.P.MouseButton(d), own.Pass, () => own.Native.Window.LookOf(hit)), x, y, 300, 120);
            // the native answer buttons rest until the server answers
            if (hit.Part is CommunityPart.Cancel or CommunityPart.Accept or CommunityPart.Decline)
                foreach (var l in new[] { theirs, ours }) l.RemoveRange(5, l.Count - 5);
            string t = PartLooks.Line(theirs), o = PartLooks.Line(ours), s = string.Join(";", movie.Sent), so = string.Join(";", own.Sent);
            if (t != o || s != so) apart.Add($"{hit}:\n  movie  {t} {s}\n  native {o} {so}");
        }
        Assert.That(apart, Is.Empty, places.Count + " parts\n" + string.Join("\n", apart));
    }
}
