using System.Linq;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Quest;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The window of a box to pick from drawn without its movie, on the desktop and on the phone.</summary>
public partial class SelectItemBoxTests
{
    static readonly BoardLook[] Looks = { BoardLook.Desktop, BoardLook.Phone }, AllLooks = { BoardLook.Movie, BoardLook.Desktop, BoardLook.Phone };

    sealed partial class Rig
    {
        public SelectBoxWindowHost Pc;
        public PhoneSelectBoxHost Page;
        public PhoneHand Finger;
        public PhoneScreen? Screen;
        public double Text = 1;

        Player Drawn(BoardLook look)
        {
            (Pc, Page, Finger, C.Native) = (null, null, null, null);
            if (look == BoardLook.Movie) return null;
            C.SelectedOverride = null;
            if (look == BoardLook.Desktop) { Pc = new SelectBoxWindowHost(C); return Pc.Player; }
            Page = new PhoneSelectBoxHost(C, new PhoneSelectBoxWindow(PhoneHand.KitOf(Screen, Text)));
            Finger = new PhoneHand(Page.Window);
            Page.Window.Clock = Finger.Clock;
            return Page.Player;
        }

        public SelectBoxBoard Board => Pc?.Window.Board ?? Page.Window.Board;

        /// <summary>The open window in another look, as the hud replaces it.</summary>
        public void Switch(BoardLook look)
        {
            C.KeepPicks();
            Host.Unload();
            Pc?.Release();
            Page?.Release();
            Load(look);
        }

        public void Tap(int row)
        {
            if (Pc != null) { RewardHand.Click(Pc.Window, new(RewardPart.Tile, row)); return; }
            // a second tap at the same place counts only after a moment: a double tap is one
            if (Page != null) { Finger.Run(1); Finger.Tap(Page.Window.Items, "items " + row); return; }
            // MultiSelectTileCacheList.onListItemClick: the clicked renderer turns over, then the list says so
            var list = Host.Child("m_selectItemList");
            var tile = Host.Invoke(list, "getRendererAt", row);
            Host.Set(tile, "selected", !Rt.ToBoolean(Host.Get(tile, "selected")));
            C.Refresh();
        }

        public void Press()
        {
            if (Pc != null) RewardHand.Click(Pc.Window, new(RewardPart.Button));
            else if (Page != null) Finger.Tap(Page.Window.Materials, "take");
            else C.OnOk();
        }

        public bool Lit => Pc != null ? Pc.Window.Enabled(new(RewardPart.Button)) : Page != null ? !Finger.Part(Page.Window.Materials, "take").Off
            : Rt.ToBoolean(Host.Get(Host.Child("m_okButton"), "enabled"));
    }

    [Test]
    [GameData]
    public void NoBoxOfTheDataLetsMoreBePickedThanTheWindowHasPlacesFor()
    {
        Packs();
        var most = ItemSweep.All(packs, new GameTables(packs, "en").Items).Where(static d => d.FunctionName == "SelectItemBox").Max(static d => d.SelectItemBoxCount);
        TestContext.Out.WriteLine($"at most {most}");
        Assert.That(most, Is.InRange(1, SelectItemBoxState.SlotCount));
    }

    static Rig Open(BoardLook look, int count, int least = 3)
    {
        Packs();
        int box = FirstBox(packs, least);
        Assert.That(box, Is.Not.EqualTo(0), $"no box with {least} rewards");
        return new Rig(count, box, movieSelection: true, look: look);
    }

    [Test]
    [GameData]
    public void AHeldButtonLeavesTheTooltipsAsTheMoviesDoes()
    {
        using var movie = Open(BoardLook.Movie, 2);
        using var native = Open(BoardLook.Desktop, 2);
        // the movie remembers a press that ended on another tile: the next release over that tile picks it. The native window forgets it
        HeldTooltips.AreTheMovies(movie.Host, native.Host, native.Pc, native.Pc.Window.Width, native.Pc.Window.Height, round: false);
    }

    [Test]
    [GameData]
    public void EveryLookSendsTheSamePicksOnce([ValueSource(nameof(AllLooks))] BoardLook look)
    {
        using var r = Open(look, 2);
        Assert.That(r.Lit, Is.False, "nothing is picked");
        r.Press();
        r.Tap(2);
        r.Press();
        Assert.That((r.Lit, r.Opened.Count), Is.EqualTo((false, 0)), "one of two");
        r.Tap(0);
        Assert.That(r.Lit, Is.True);
        r.Press();
        r.Press();
        Assert.That(r.Opened.Select(o => o.Item2), Is.EqualTo(new[] { "0,2" }), "in the list's order, once");
        Assert.That((r.Closes, r.Sounds.Single()), Is.EqualTo((1, "select_confirm")));
    }

    [Test]
    [GameData]
    public void TheWindowShowsTheBoxsRewardsAndWhatIsPicked([ValueSource(nameof(Looks))] BoardLook look)
    {
        using var r = Open(look, 2);
        Assert.That(r.Board.Rewards, Has.Count.EqualTo(r.C.State.Rewards.Count));
        for (int i = 0; i < r.Board.Rewards.Count; i++)
        {
            var item = r.Model.ItemSlots[r.Board.Rewards[i]].Item;
            var row = r.C.State.Rewards[i];
            Assert.That((item.ItemId, item.Rarity), Is.EqualTo((row.ItemId, row.Rank == 0 ? item.Data.Rank : row.Rank)), "in the server's order");
        }
        string none = r.Board.Text;
        Assert.That(none, Is.EqualTo(ClientFormat.Format(r.Model.Tables.Common("s_selectItemBox_select_notice"), 2)));
        r.Tap(1);
        Assert.That((r.Board.Text, r.Board.Picked.Single()), Is.EqualTo((ClientFormat.Format(r.Model.Tables.Common("s_selectItemBox_select_itemCount"), 1, 2), 1)));
        r.Tap(1);
        Assert.That((r.Board.Text, r.Board.Picked.Count), Is.EqualTo((none, 0)), "the second tap takes it back");
        Assert.That(r.Board.Label, Is.EqualTo(r.Model.Tables.Common("s_selectItemBox_select_ok")));
    }

    [Test]
    [GameData]
    public void OneTooManyIsRefusedWithTheNotice([ValueSource(nameof(Looks))] BoardLook look)
    {
        using var r = Open(look, 2);
        r.Tap(0);
        r.Tap(2);
        r.Tap(1);
        Assert.That((r.Board.Picked.ToArray(), r.Notices.Single()), Is.EqualTo((new[] { 0, 2 }, "s_selectItemBox_cant_select_more")));
        r.Press();
        Assert.That(r.Opened.Single().Item2, Is.EqualTo("0,2"));
    }

    [Test]
    [GameData]
    public void WhereOneIsTakenAFingerChangesItsMind()
    {
        using var pc = Open(BoardLook.Desktop, 1);
        pc.Tap(0);
        pc.Tap(1);
        Assert.That((pc.Board.Picked.Single(), pc.Notices.Count), Is.EqualTo((0, 1)), "the original's list keeps the first");
        using var r = Open(BoardLook.Phone, 1);
        r.Tap(0);
        r.Tap(1);
        Assert.That((r.Board.Picked.Single(), r.Page.Window.ShownReward, r.Notices.Count), Is.EqualTo((1, 1, 0)));
        r.Tap(1);
        Assert.That(r.Board.Picked, Is.Empty);
        r.Tap(2);
        r.Press();
        Assert.That(r.Opened.Single().Item2, Is.EqualTo("2"));
    }

    [Test]
    [GameData]
    public void ABoxThatIsGoneIsNotOpenedAndTheWindowStaysClosable([ValueSource(nameof(Looks))] BoardLook look)
    {
        using var r = Open(look, 1);
        r.Tap(0);
        r.C.FindItem = _ => null;
        r.C.BagChanged();
        Assert.That(r.Lit, Is.False);
        r.Press();
        Assert.That((r.Opened.Count, r.Closes), Is.EqualTo((0, 0)));
        Assert.That((r.C.EscapeKey(), r.Closes), Is.EqualTo((true, 1)), "the key that closes windows");
        r.C.Pick(1);
        r.C.BagChanged();
        Assert.That((r.Opened.Count, r.Closes), Is.EqualTo((0, 1)), "nothing after it");
    }

    [Test]
    [GameData]
    public void AnotherLookKeepsWhatIsPicked()
    {
        using var r = Open(BoardLook.Desktop, 2);
        r.Tap(0);
        r.Tap(2);
        foreach (var look in new[] { BoardLook.Phone, BoardLook.Movie, BoardLook.Desktop, BoardLook.Movie, BoardLook.Phone })
        {
            r.Switch(look);
            Assert.That(r.Lit, Is.True, look + " still has both");
        }
        Assert.That((r.Closes, r.Opened.Count), Is.EqualTo((0, 0)));
        r.Press();
        Assert.That(r.Opened.Single().Item2, Is.EqualTo("0,2"));
        Assert.That(r.Model.ItemSlots.Keys.Where(k => k.StartsWith(r.C.TypeName)), Is.Empty, "no slot stays behind");
    }

    [Test]
    [GameData]
    public void ABoxWithoutRewardsStillHasItsWindow([ValueSource(nameof(Looks))] BoardLook look)
    {
        using var r = new Rig(0, 1, look: look);
        Assert.That((r.Board.Rewards.Count, r.Lit), Is.EqualTo((0, false)));
        r.Press();
        r.C.EscapeKey();
        Assert.That((r.Opened.Count, r.Closes), Is.EqualTo((0, 1)));
    }

    [Test]
    [GameData]
    public void ThePadPicksAndAsksBeforeItTakes()
    {
        using var r = Open(BoardLook.Desktop, 1);
        var f = PadWalk.On(r.Pc);
        Assert.That(f.StandOn((int)RewardPart.Tile, 1), Is.True);
        f.Act(Pad.PadAct.Confirm);
        Assert.That(r.Board.Picked.Single(), Is.EqualTo(1));
        RewardHand.PadAsksOnce(r.Pc, 0, () => r.Opened.Count);
        Assert.That(r.Opened.Single().Item2, Is.EqualTo("1"));
    }

    [Test]
    [GameData]
    public void TheListScrollsAndAPickKeepsItsPlace()
    {
        using var r = Open(BoardLook.Desktop, 1, 20);
        var w = r.Pc.Window;
        int last = r.Board.Rewards.Count - 1;
        r.Tap(last);
        Assert.That((w.List.First > 0, r.Board.Picked.Single()), Is.EqualTo((true, last)));
        var b = w.BoxOf(new(RewardPart.Tile, last));
        w.Wheel(b.X + 5, b.Y + 5, 100);
        Assert.That((w.List.First, w.RowAt(0)), Is.EqualTo((0, 0)));
        RewardHand.RestCostsNothing(w);
    }

    [Test]
    [GameData]
    public void ThePhonesPageFitsEveryScreen([Values(1, 6)] int picks, [Values(1, 1.5, 2)] double text)
    {
        foreach (var screen in BoardHand.Screens)
        {
            Packs();
            using var r = new Rig(picks, FirstBox(packs, 7), look: BoardLook.Movie) { Screen = screen, Text = text };
            r.Switch(BoardLook.Phone);
            r.Finger.PartsFit($"{screen.Width} x {screen.Height}, nothing picked");
            for (int i = 0; i < picks; i++) r.Tap(i);
            r.Finger.PartsFit($"{screen.Width} x {screen.Height}, {picks} picked");
            Assert.That(r.Board.Picked, Has.Count.EqualTo(picks));
            Assert.That(r.Page.Window.Materials.Parts.Count(p => p.Name.StartsWith("picked ") && p.Binding != null), Is.EqualTo(picks), "a row each");
        }
    }

    /// <summary>The window is dragged by its title bar and keeps its place in every look.</summary>
    [Test]
    [GameData]
    public void TheBarMovesTheWindow()
    {
        using var r = Open(BoardLook.Desktop, 2);
        RewardHand.BarKeepsThePlace(r.Pc.Window, () => r.Host, r.C, r.Switch);
    }
}
