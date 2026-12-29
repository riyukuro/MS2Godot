using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Ms2.Net.Extended;
using Ms2.Net.Wire;
using Ms2.Ui.Extended;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2Godot.Ui;
using Key = Godot.Key;

namespace Ms2Godot.Tests;

/// <summary>The wanted board (progress_window and phone_progress with --window wanted, and the data of an extended server): eight notices of
/// each kind and state, two of them held.</summary>
sealed class WantedBoardCase : TableCase
{
    public override string MovieField => "wantedBoardMovie";
    public override string ControllerField => "wantedBoard";
    public override string OwnWord => "$s_wanted_board_title";
    public override System.Type Page => typeof(PhoneWantedBoardWindow);
    // its posters are of one height with their parts in line; the movie's are as high as their words
    public override Godot.Rect2? Unlike => new Godot.Rect2(0, 58, (float)WantedBoardWindow.W, (float)WantedBoardWindow.H - 58);

    // the movie counts the posters it hides as its width and opens left of the middle: no square of the two lies on the same place
    public override (double Far, int NearMost) Likeness => (256, int.MaxValue);
    public override bool HoldTimes(bool hold)
    {
        if (hold) { long now = Book.Clock(); (running, Book.Clock) = (Book.Clock, () => now); }
        else Book.Clock = running;
        return true;
    }
    System.Func<long> running;

    WantedBoardBook Book => D.Field<WantedBoardBook>("wantedBook");
    WantedNotice[] notices;

    public override void Prepare()
    {
        notices = WantedBoardFixture.Notices(WantedBoardTable.Of(D.Field<UiAssets>("assets").Packs, "en"));
        Book.Send = p => D.Sent.Add(p);
        // the items' data, which an open would first read on a worker
        var board = new WantedBoardDialogController { Book = new(), Quests = Quests };
        board.Book.Apply(new() { Kind = WantedBoardMessage.Open, Notices = notices });
        foreach (int id in board.ItemIds(Model)) Model.Tables.Items.Get(id);
    }
    public override void Open() => Apply(WantedBoardMessage.Open);
    void Apply(byte kind) { if (WantedBoardMessage.TryRead(WantedBoardFixture.Write(kind, 18727, notices), out var m)) Book.Apply(m); }
    void Now(int i, WantedState state) { notices[i] = notices[i] with { State = state }; Apply(WantedBoardMessage.Update); }
    static IEnumerable<int> Of(WantedBoardView v, WantedState state) => Enumerable.Range(0, v.Cards.Count).Where(i => v.Cards[i].State == state);

    public override async Task Mouse(PlacedWindow window)
    {
        var w = (WantedBoardWindow)window;
        int open = Of(w.View, WantedState.Open).First(), ready = Of(w.View, WantedState.Ready).First();
        await D.Over((int)WantedSpot.Act, open);
        await D.Look("button-over", aside: false);
        await D.Over((int)WantedSpot.Item, open * WantedBoardDialogController.ItemsOnCard);
        await D.Seconds(0.8);
        await D.Look("slot-tip", aside: false);
        D.Nothing("looking about");
        await D.Click(WantedSpot.Act, open, 2);
        D.Once<WantedBoardRequest>("two presses on Start ask once");
        await D.Look("waiting");
        Now(open, WantedState.InProgress);
        await D.Look("full");
        await D.Click(WantedSpot.Act, ready, 2);
        D.Once<WantedBoardRequest>("two presses on a reward ask once");
        Now(ready, WantedState.Claimed);
        await D.Look("claimed");
        for (int i = 0; i < WantedBoardWindow.Page; i++) await D.Click(WantedSpot.On);
        await D.Look("page2");
        D.Check(w.FirstShown == WantedBoardWindow.Page, "each press of the arrow goes on by a notice");
        for (int i = 0; i < WantedBoardWindow.Page; i++) await D.Click(WantedSpot.Back);
        D.Nothing("turning the pages");
        await D.Look("page1");
    }

    public override async Task Fingers(PhoneWindow page)
    {
        var w = (PhoneWantedBoardWindow)page;
        var area = w.Areas.First(static a => a.List is { Parts.Count: > 0 });
        int open = Of(w.View, WantedState.Open).First(), ready = Of(w.View, WantedState.Ready).First();
        await D.Tap(area, "act " + w.View.Cards[open].Quest, 2);
        D.Once<WantedBoardRequest>("two taps on Start ask once");
        await D.Look("waiting");
        Now(open, WantedState.InProgress);
        await D.Look("full");
        await D.Tap(area, "notice " + w.View.Cards[ready].Quest);
        await D.Look("sheet");
        await D.Press(Key.Escape);
        D.Check(w.PopupName == null && D.IsOpen, "Back shuts the panel alone");
        await D.Tap(area, "act " + w.View.Cards[ready].Quest, 2);
        D.Once<WantedBoardRequest>("two taps on a reward ask once");
        Now(ready, WantedState.Claimed);
        await D.Look("claimed");
        await D.Swipe(area, 1500);
        await D.Look("swiped");
        int boss = w.View.Cards.ToList().FindIndex(static c => c.Poster.Kind == WantedKind.FieldBoss);
        await D.Tap(area, "notice " + w.View.Cards[boss].Quest);
        await D.Look("boss");
        await D.Press(Key.Escape);
        D.Nothing("looking about");
    }
}
