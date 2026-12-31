using Ms2.Net.Wire;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;
using Ms2.Ui.Shop;
using Ms2.Ui.Skills;
using Ms2Godot.Tests;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>What holds for each of the windows of the play: the helper of someone who fishes or plays music, the arenas, the ranked fights and the lobby of the survival rounds (needs MS2_DATA).</summary>
[DataFixture]
public class PlayWindowsTests
{
    public enum Shown { Fishes, FishesOn, Plays, Arena, ArenaWaits, ArenaFound, Duel, DuelRegistered, DuelResult, Lobby, LobbyWaits, LobbyReward, LobbyMost, SurvivalEnds, SurvivalLevel }
    static readonly PhoneScreen[] Screens = { PhonePartsTests.Phone, new(2400, 1080, 400, Left: 110), new(1280, 720, 267, Left: 60), new(1280, 720, 320) };

    /// <summary>What a window asked the server for and told in boxes, and the managers the server's word goes to.</summary>
    sealed class Line
    {
        public readonly List<IOutPacket> Sent = new();
        public int Boxes;
        public PvpManager Fights;
        public MapleSurvivalManager Rounds;
        /// <summary>What the scene does after the server's word.</summary>
        public Action Answered;
        public void Comes(PvpMessage m) { Fights.Apply(m); Answered(); }
        public void Waits(bool on) { PlayStock.Waits(Rounds, on); Answered(); }
    }

    static ProgressHand Open(Shown what, bool phone, PhoneScreen? on = null, double size = 1, Line line = null)
    {
        var hand = Made(what, phone, on, size, line ?? new());
        // in the game the scene looks for room for a card
        if (hand.Page is PhoneCardWindow { M: var m } card) card.Place(new PhoneRect(m.SafeLeft, m.SafeTop, m.SafeRight - m.SafeLeft, m.SafeBottom - m.SafeTop), [], 0);
        return hand;
    }

    static ProgressHand Made(Shown what, bool phone, PhoneScreen? on, double size, Line line)
    {
        var model = ProgressData.Of.Model(60);
        static void Let() { }
        ProgressHand Hand<TView>(UiController c, TView view, Func<(PlacedWindowHost, PlacedWindow)> pc, Func<PhoneKit, PhoneProgressWindow> page) where TView : WindowView =>
            new(c, model, phone, pc, kit => { var p = page(kit); return (p, new PhoneProgressHost(c, p, Let)); }, on, size);
        switch (what)
        {
            case Shown.Fishes or Shown.FishesOn or Shown.Plays:
            {
                var baits = PlayStock.Baits(model.Tables).Take(3).ToList();
                uint auto = what == Shown.Fishes ? 0u : 5u;
                var c = new SystemShopController
                {
                    Mode = what == Shown.Plays ? 5 : 4, HasAutoFishingBuff = static () => true, CanPlayEnsemble = static () => true, GetAutoFishingCount = () => (int)auto, GetAutoInstrumentCount = () => auto,
                    GetBaitId = () => baits[0], FindBaitItem = id => PlayStock.Bait(model.Tables, id), BagBaits = () => baits.Select(id => PlayStock.Bait(model.Tables, id)), CanUseBait = static _ => true,
                };
                var view = new SystemShopView();
                c.Native = view;
                var hand = Hand(c, view, () => { var h = new SystemShopWindowHost(c, view, Let); return (h, h.Window); }, kit => new PhoneSystemShopWindow(kit, view));
                if (what == Shown.Plays) c.RefreshInstrument(); else c.RefreshFishing();
                return hand;
            }
            case Shown.Arena or Shown.ArenaWaits or Shown.ArenaFound:
            {
                var pvp = new PvpManager(new PvpRankingList());
                PlayStock.Waits(pvp, 0, 4);
                var c = PlayStock.Arena(model, pvp);
                (line.Fights, line.Answered, c.Send, c.ShowBox) = (pvp, c.Refresh, line.Sent.Add, _ => line.Boxes++);
                var view = new ArenaView();
                c.Native = view;
                var hand = Hand(c, view, () => { var h = new ArenaWindowHost(c, view, Let); return (h, h.Window); }, kit => new PhoneArenaWindow(kit, view));
                if (what != Shown.Arena) { pvp.SetPvPState(what == Shown.ArenaWaits ? 1 : 2, 1); c.Refresh(); }
                return hand;
            }
            case Shown.Duel or Shown.DuelRegistered:
            {
                var pvp = new PvpManager(new PvpRankingList());
                PlayStock.Record(pvp, 1630, 1712, 25); PlayStock.History(pvp);
                var c = PlayStock.RankDuel(model, ProgressData.Of.Packs, pvp);
                (line.Fights, line.Answered, pvp.RankDuel.Send, c.ShowBox) = (pvp, c.UpdateRegisterButtons, line.Sent.Add, _ => line.Boxes++);
                var view = new RankDuelView();
                c.Native = view;
                var hand = Hand(c, view, () => { var h = new RankDuelWindowHost(c, view, Let); return (h, h.Window); }, kit => new PhoneRankDuelWindow(kit, view));
                if (what == Shown.DuelRegistered) { pvp.Apply(new PvpRankDuelRegistered()); c.UpdateRegisterButtons(); }
                return hand;
            }
            case Shown.DuelResult:
            {
                var c = PlayStock.DuelResult(model);
                c.SetResult(PlayStock.Won);
                var view = new DuelResultView();
                c.Native = view;
                return Hand(c, view, () => { var h = new DuelResultWindowHost(c, view, Let); return (h, h.Window); }, kit => new PhoneDuelResultWindow(kit, view));
            }
            case Shown.SurvivalEnds or Shown.SurvivalLevel:
            {
                var survival = new MapleSurvivalManager();
                PlayStock.Ends(survival, model, 1, 1110, counts: true, rose: what == Shown.SurvivalLevel, items: 5, bonus: true);
                var c = new SurvivalGameResultDialogController(survival)
                {
                    CommonByKey = model.Tables.Common, Table = () => model.Tables.MapleSurvival, FeatureEnabled = static _ => true, HasLocalPlayer = static () => true, FieldId = static () => 63000001,
                };
                var view = new SurvivalResultView();
                c.Native = view;
                var hand = Hand(c, view, () => { var h = new SurvivalResultWindowHost(c, view, Let); return (h, h.Window); }, kit => new PhoneSurvivalResultWindow(kit, view));
                c.Show();
                return hand;
            }
            default:
            {
                long now = 0;
                var survival = new MapleSurvivalManager { Send = line.Sent.Add, Throttle = new(), NowMsec = () => now += 5000, Gms2 = () => model.Tables.Global };
                PlayStock.Season(survival, model, 1530);
                PlayStock.Level(survival, what == Shown.Lobby ? 1 : 5000, 120, what == Shown.LobbyMost ? 99999 : PlayStock.Taken(model, 0));
                PlayStock.Waits(survival, what == Shown.LobbyWaits);
                var c = new MapleSurvivalDialogController(survival)
                {
                    CommonByKey = model.Tables.Common, Table = () => model.Tables.MapleSurvival, FeatureEnabled = model.IsFeatureEnabled, CurrentSeason = () => PlayStock.SeasonOf(model),
                };
                (line.Rounds, line.Answered) = (survival, c.RefreshState);
                var view = new SurvivalLobbyView();
                c.Native = view;
                return Hand(c, view, () => { var h = new SurvivalLobbyWindowHost(c, view, Let); return (h, h.Window); }, kit => new PhoneSurvivalLobbyWindow(kit, view));
            }
        }
    }

    [Test, GameData]
    public void ThePhonePageFits([Values] Shown what, [ValueSource(nameof(Screens))] PhoneScreen on, [Values(1, 1.5, 2)] double size)
    {
        var hand = Open(what, true, on, size);
        hand.Run(3);
        hand.PartsFit(what.ToString());
        Assert.That(hand.Says(), Is.Not.Empty);
        hand.Close();
    }

    /// <summary>The engine's window has none of the movie's functions: one that is asked for all the same is told as a warning each time.</summary>
    [Test, GameData]
    public void NothingOfTheMovieIsAskedFor([Values] Shown what, [Values] bool phone)
    {
        var hand = Open(what, phone);
        hand.Run(3);
        Assert.That(hand.Errors, Is.Empty);
        hand.Close();
    }

    [Test, GameData]
    public void APadReachesEverything([Values] Shown what)
    {
        var hand = Open(what, false);
        hand.Run(3);
        hand.PadReachesAll();
        hand.Close();
    }

    [Test, GameData]
    public void ItRestsForNothing([Values(Shown.Fishes, Shown.Arena, Shown.Duel, Shown.DuelResult, Shown.Lobby, Shown.LobbyMost, Shown.SurvivalEnds)] Shown what, [Values] bool phone)
    {
        var hand = Open(what, phone);
        hand.RestsForNothing();
        hand.Close();
    }

    [Test, GameData]
    public void AFingerPicksTheBaitFromAList()
    {
        var hand = Open(Shown.Fishes, true);
        hand.Tap("bait");
        hand.PartsFit("the baits");
        Assert.That(hand.Has("bait 1"), Is.True);
        hand.Close();
    }

    static void Press(ProgressHand hand, Enum spot)
    {
        if (hand.Page != null) hand.Tap("act"); else hand.Click(spot);
        hand.Run(0.2);
    }

    /// <summary>One press asks the server once, the server's word decides what the next press does, and nothing is asked by the change itself.</summary>
    static void Asks(ProgressHand hand, Line line, Enum spot, int packets, int told, string when)
    {
        (int sent, int shown) = (line.Sent.Count, line.Boxes);
        hand.Run(0.2);
        Assert.That(line.Sent, Has.Count.EqualTo(sent), when + ": nothing goes by itself");
        Press(hand, spot);
        Assert.That((line.Sent.Count - sent, line.Boxes - shown), Is.EqualTo((packets, told)), when);
    }

    [Test, GameData]
    public void AnArenaMatchIsFoundAndLostWhileTheWindowIsOpen([Values] bool phone)
    {
        var line = new Line();
        var hand = Open(Shown.Arena, phone, line: line);
        Asks(hand, line, ArenaSpot.Act, 1, 0, "register");
        Assert.That(line.Sent[^1], Is.EqualTo(new PvpArenaRegisterRequest(1)));
        line.Comes(new PvpArenaRegistered(1));
        Asks(hand, line, ArenaSpot.Act, 1, 0, "cancel while it waits");
        Assert.That(line.Sent[^1], Is.EqualTo(new PvpRequest(10)));
        line.Comes(new PvpArenaMatched(1));
        Asks(hand, line, ArenaSpot.Act, 1, 0, "enter the match");
        Assert.That(line.Sent[^1], Is.EqualTo(new PvpRequest(0x0b)));
        line.Comes(new PvpArenaCancelled());
        Asks(hand, line, ArenaSpot.Act, 1, 0, "the match is lost: register again");
        Assert.That(line.Sent[^1], Is.EqualTo(new PvpArenaRegisterRequest(1)));
        hand.Close();
    }

    [Test, GameData]
    public void ADuelIsFoundAndLostWhileTheWindowIsOpen([Values] bool phone)
    {
        var line = new Line();
        var hand = Open(Shown.Duel, phone, line: line);
        Asks(hand, line, DuelSpot.Act, 1, 0, "register");
        Assert.That(line.Sent[^1], Is.EqualTo(new PvpRequest(0xe)));
        line.Comes(new PvpRankDuelRegistered());
        Asks(hand, line, DuelSpot.Act, 1, 0, "cancel while it waits");
        Assert.That(line.Sent[^1], Is.EqualTo(new PvpRequest(0xf)));
        line.Comes(new PvpRankDuelMatch(true));
        Asks(hand, line, DuelSpot.Act, 0, 1, "matched: the window tells it");
        line.Comes(new PvpRankDuelMatch(false));
        Asks(hand, line, DuelSpot.Act, 1, 0, "the match is lost: register again");
        hand.Close();
    }

    [Test, GameData]
    public void ARoundIsWaitedForAndCancelledWhileTheLobbyIsOpen([Values] bool phone)
    {
        var line = new Line();
        var hand = Open(Shown.Lobby, phone, line: line);
        Asks(hand, line, LobbySpot.Act, 1, 0, "register");
        line.Waits(true);
        Asks(hand, line, LobbySpot.Act, 1, 0, "cancel while it waits");
        line.Waits(false);
        Asks(hand, line, LobbySpot.Act, 1, 0, "register again");
        hand.Close();
    }

    /// <summary>The server's word may come between the drawing of a page and the finger: a button never does what it does not say.</summary>
    [Test, GameData]
    public void AButtonDoesOnlyWhatItSays([Values(Shown.Arena, Shown.Duel, Shown.Lobby)] Shown what)
    {
        var line = new Line();
        var hand = Open(what, true, line: line);
        var old = hand.Part("act");
        if (what == Shown.Lobby) line.Waits(true);
        else line.Comes(what == Shown.Arena ? new PvpArenaRegistered(1) : new PvpRankDuelRegistered());
        old.Tap();
        Assert.That(line.Sent, Is.Empty);
        hand.Tap("act");
        Assert.That(line.Sent, Has.Count.EqualTo(1));
        hand.Close();
    }
}
