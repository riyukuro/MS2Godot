using System.Reflection;
using Ms2.Formats.World;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The story book viewer as the engine draws it for a mouse and as a phone's page (needs MS2_DATA).</summary>
[DataFixture]
public class CartoonWindowTests
{
    static StoryBookTable Books => ProgressData.Of.Model(60).Tables.StoryBooks;

    static (CartoonDialogController C, ProgressHand Hand) Open(bool phone, int id, PhoneScreen? screen = null, double text = 1)
    {
        var model = ProgressData.Of.Model(60);
        model.Keys = new KeyTable(ProgressData.Of.Packs, "en");
        var book = new CartoonBook(() => model.Tables.StoryBooks);
        book.OnPacket(id, null, static () => { });
        var c = new CartoonDialogController(book);
        return (c, new(c, model, phone, () => { var h = new CartoonWindowHost(c); return (h, h.Window); },
            kit => { var page = new PhoneCartoonWindow(kit); c.Native = page.View; return (page, new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; })); }, screen, text));
    }

    /// <summary>The longest book of a kind.</summary>
    static int Of(int type) => Books.Ids.Where(id => Books.GetData(id).Type == type).OrderByDescending(Books.GetMaxPage).ThenBy(id => id).First();
    static void Press(ProgressHand hand, bool phone, bool prev)
    {
        if (phone) hand.Tap(prev ? "prev" : "next"); else hand.Click(prev ? CartoonSpot.Prev : CartoonSpot.Next);
    }

    [GameData, Test]
    public void APageThatHasJustComeTakesNoPress()
    {
        var (c, hand) = Open(true, Of(1));
        hand.Close();
        hand.Waits = 0;
        hand.Reopen(true);
        int first = c.Book.Page;
        hand.Tap("next");
        Assert.That(c.Book.Page, Is.EqualTo(first), "the finger was on the field");
        hand.Run(0.4);
        hand.Tap("next");
        Assert.That(c.Book.Page, Is.GreaterThan(first));
    }

    [GameData, Test]
    public void EveryBookTurnsToItsLastPageAndBack([Values] bool phone)
    {
        foreach (int id in Books.Ids.Where(id => Books.GetData(id).Type != 0))
        {
            var (c, hand) = Open(phone, id);
            var (v, b, seen) = (c.Native, Books.GetData(id), new List<int>());
            Assert.That((v.Type, v.PrevOn, v.NextOn), Is.EqualTo((b.Type, false, b.MaxPage > (v.Single ? 1 : 2))), $"{id}");
            while (true)
            {
                foreach (var page in new[] { v.Left, v.Right }) if (page != null) { seen.Add(page.Number); Assert.That(page, Is.SameAs(b.Pages[page.Number])); }
                if (!v.NextOn) break;
                Press(hand, phone, false);
            }
            Assert.That(seen, Is.EqualTo(b.Pages.Keys.Where(n => n > 0 && n <= b.MaxPage).OrderBy(n => n)), $"{id}");
            int last = c.Book.Page;
            Press(hand, phone, false);
            Assert.That(c.Book.Page, Is.EqualTo(last), $"{id}: nothing after the last page");
            while (v.PrevOn) Press(hand, phone, true);
            Assert.That((v.Left, v.PrevOn), Is.EqualTo((b.Pages.GetValueOrDefault(1), false)), $"{id}");
            Assert.That(hand.Errors, Is.Empty);
            hand.Close();
        }
    }

    [GameData, Test]
    public void TheOtherFormShowsTheSamePages()
    {
        var (c, hand) = Open(false, Of(StoryBookTable.Book));
        Press(hand, false, false);
        var pages = (c.Native.Left, c.Native.Right, c.Native.PrevOn, c.Native.NextOn);
        hand.Switch(true);
        Assert.That((c.Native.Left, c.Native.Right, c.Native.PrevOn, c.Native.NextOn), Is.EqualTo(pages));
        hand.Switch(false);
        Assert.That((c.Native.Left, c.Native.Right, c.Native.PrevOn, c.Native.NextOn), Is.EqualTo(pages));
        Assert.That(c.Book.Page, Is.EqualTo(4));
    }

    /// <summary>As the movie's buttons: a key is heard while its button can still be pressed after the turn.</summary>
    [GameData, Test, NonParallelizable]
    public void AKeyIsHeardWhileItsButtonIsLit([Values] bool phone)
    {
        var (c, hand) = Open(phone, Of(StoryBookTable.Book));
        var heard = new List<bool>();
        var lit = new List<bool>();
        bool any = false;
        UiSound.Requested = (name, _) => any |= name == UiSound.ButtonClick;
        try
        {
            foreach (int key in Enumerable.Repeat(CartoonBook.NextKey, 40).Concat(Enumerable.Repeat(CartoonBook.PrevKey, 40)))
            {
                any = false;
                c.KeyDown(key);
                c.KeyUp(key);
                heard.Add(any);
                lit.Add(key == CartoonBook.NextKey ? c.Native.NextOn : c.Native.PrevOn);
            }
        }
        finally { UiSound.Requested = null; }
        Assert.That(heard, Is.EqualTo(lit));
        Assert.That((heard[0], heard[39], heard[40], heard[79]), Is.EqualTo((true, false, true, false)));
        hand.Close();
    }

    /// <summary>As in the movie: a turn sets its two buttons anew, so the clicked one rests until the mouse comes to it again.</summary>
    [GameData, Test]
    public void AClickedKeyRestsUntilTheMouseComesAgain()
    {
        var (c, hand) = Open(false, Of(StoryBookTable.Book));
        var win = ((CartoonWindowHost)hand.PcHost).Window;
        Assert.That(hand.Reaches(CartoonSpot.Next), Is.True);
        Assert.That(win.Rests(CartoonSpot.Next), Is.False);
        hand.Click(CartoonSpot.Next);
        Assert.That((c.Book.Page, win.Rests(CartoonSpot.Next), win.Rests(CartoonSpot.Prev)), Is.EqualTo((4, true, false)));
        Assert.That(hand.Reaches(CartoonSpot.Prev), Is.True);
        Assert.That(win.Rests(CartoonSpot.Next), Is.False);
        Assert.That(hand.Reaches(CartoonSpot.Next), Is.True);
        Assert.That(win.Rests(CartoonSpot.Next), Is.False, "it lights up again");
        hand.Click(CartoonSpot.Next);
        Assert.That(c.Book.Page, Is.EqualTo(6));
        for (int i = 0; i < 2; i++) hand.Click(CartoonSpot.Prev);
        Assert.That(c.Native.PrevOn, Is.False);
        c.KeyDown(CartoonBook.NextKey);
        c.KeyUp(CartoonBook.NextKey);
        Assert.That((c.Native.PrevOn, win.Rests(CartoonSpot.Prev)), Is.EqualTo((true, false)), "it was off, and lights up under the mouse");
        hand.Close();
    }

    /// <summary>The page keys are the viewer's as long as it is open, however often its form changes.</summary>
    [GameData, Test]
    public void TheKeysTurnAndGoWithTheWindow([Values] bool phone)
    {
        var (c, hand) = Open(phone, Of(StoryBookTable.Book));
        var keys = hand.Model.Keys;
        Assert.That(keys.IsShortKey(CartoonBook.PrevKey) && keys.IsShortKey(CartoonBook.NextKey), Is.True);
        Assert.That(c.KeyDown(CartoonBook.NextKey), Is.True);
        Assert.That((c.Book.Page, c.Native.NextHeld), Is.EqualTo((4, true)));
        c.KeyUp(CartoonBook.NextKey);
        Assert.That((c.Book.Page, c.Native.NextHeld), Is.EqualTo((4, false)));
        hand.Switch(!phone);
        c.Close();
        hand.Run(1);
        Assert.That(keys.IsShortKey(CartoonBook.PrevKey) || keys.IsShortKey(CartoonBook.NextKey), Is.False);
        Assert.That((c.IsClosed, c.Book.BookId, c.Book.Page), Is.EqualTo((true, 0, 0)));
    }

    /// <summary>Each kind of paper has its own size: the window stands in the middle with it, and the way out is on the screen.</summary>
    [GameData, Test]
    public void EveryPaperStandsInTheMiddle([Values(1920, 1280)] int wide)
    {
        double high = wide * 9 / 16d;
        foreach (int type in new[] { StoryBookTable.Book, StoryBookTable.Sketchbook, StoryBookTable.Magazine, StoryBookTable.AdPaper })
        {
            var (c, hand) = Open(false, Of(type));
            hand.Stage(wide, high);
            hand.Run(1);
            Middle($"kind {type}");
            // the packet of another kind while it is open
            c.Book.OnPacket(Of(type == StoryBookTable.AdPaper ? StoryBookTable.Book : StoryBookTable.AdPaper), c, static () => { });
            hand.Frame(0.1);
            Middle($"another after {type}");
            hand.Close();

            void Middle(string what)
            {
                var e = hand.PcHost.Entity;
                var (a, b) = (e.LocalToGlobal(0, 0), e.LocalToGlobal(hand.Pc.Width, hand.Pc.Height));
                Assert.That((a.X + b.X) / 2, Is.EqualTo(wide / 2d).Within(1.5), what);
                Assert.That((a.Y + b.Y) / 2, Is.EqualTo(high / 2).Within(1.5), what);
                Assert.That(a.X >= 0 && a.Y >= 0 && b.X <= wide && b.Y <= high, Is.True, what);
            }
        }
    }

    [GameData, Test]
    public void ABookOfAnotherKindLeavesADraggedWindowWhereItIs()
    {
        var (c, hand) = Open(false, Of(StoryBookTable.AdPaper));
        hand.Stage(1920, 1080);
        hand.Run(1);
        var e = hand.PcHost.Entity;
        var first = Middle();
        Move(first.X + 100, first.Y - 20);
        var stood = Middle();
        Take(StoryBookTable.Magazine);
        Assert.That(Middle().X, Is.EqualTo(stood.X).Within(1.5), "there is room for it");
        Assert.That(Middle().Y, Is.EqualTo(stood.Y).Within(1.5));

        Take(StoryBookTable.AdPaper);
        Move(1920 - hand.Pc.Width / 2, Middle().Y);
        Take(StoryBookTable.Sketchbook);
        var end = e.LocalToGlobal(hand.Pc.Width, 0);
        Assert.That(end.X, Is.LessThanOrEqualTo(1920.5), "the whole paper with its close button");
        Assert.That(Middle().X, Is.GreaterThan(1200), "and still at the side it was taken to");
        hand.Close();

        void Take(int type) { c.Book.OnPacket(Of(type), c, static () => { }); hand.Frame(0.1); }
        (double X, double Y) Middle() { var p = e.LocalToGlobal(hand.Pc.Width / 2, hand.Pc.Height / 2); return (p.X, p.Y); }
        void Move(double x, double y)
        {
            var (a, b) = Middle();
            (e.x, e.y) = (e.x + x - a, e.y + y - b);
            typeof(UiController).GetField("placedFromFile", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(c, true);     // as the end of a drag leaves it
        }
    }

    sealed class OneFile : ICharacterFolder
    {
        public string Text;
        public string Read(string file) => Text;
        public void Write(string file, string text) => Text = text;
    }

    /// <summary>The movie stands beside the middle and writes that down when it closes.</summary>
    [GameData, Test]
    public void OnlyAPlaceThePlayerGaveItCounts([Values] bool moved)
    {
        var (c, hand) = Open(false, Of(StoryBookTable.Book));
        var file = new DialogSettings(c.TypeName);
        file.Set("transform", "editAlign", moved ? 1 : 0);
        DialogTransform.Write(file, 171, 62, true, 1920, 1080);
        hand.Switch(false, () => hand.Folder = new OneFile { Text = file.ToString() });
        hand.Run(1);
        var e = hand.PcHost.Entity;
        var middle = e.LocalToGlobal(hand.Pc.Width / 2, hand.Pc.Height / 2);
        if (moved)
        {
            Assert.That(e.x, Is.EqualTo(171).Within(0.01));
            Assert.That(e.y, Is.EqualTo(62).Within(0.01));
        }
        else
        {
            Assert.That(middle.X, Is.EqualTo(960).Within(1.5));
            Assert.That(middle.Y, Is.EqualTo(540).Within(1.5));
        }
        hand.Close();
    }

    static IEnumerable<PhoneScreen> Screens => new PhoneScreen[] { PhonePartsTests.Phone, new(2400, 1080, 400, Left: 110), new(1280, 720, 267, Left: 60), new(1280, 720, 320) };

    [GameData, Test]
    public void ThePageFitsEveryPhone([Values(1, 1.5)] double text)
    {
        foreach (var screen in Screens)
            foreach (int type in new[] { StoryBookTable.Book, StoryBookTable.Sketchbook, StoryBookTable.Magazine, StoryBookTable.AdPaper })
            {
                var (c, hand) = Open(true, Of(type), screen, text);
                hand.PartsFit($"{screen} kind {type}");
                var pages = (ICartoonPages)c;
                pages.SetLeftPage(new(1, "", string.Concat(Enumerable.Repeat("Once upon a time there was a mushroom. ", 40)), "bottom"));
                hand.Frame(0.1);
                Assert.That(hand.Has("left 0"), Is.True);
                hand.PartsFit($"{screen} kind {type} with words");
                hand.Close();
            }
    }

    [GameData, Test]
    public void TheWordsStandWhereTheBookPutsThem()
    {
        var (c, hand) = Open(true, Of(StoryBookTable.Book));
        var box = hand.Part("left").Box;
        int At(string place)
        {
            ((ICartoonPages)c).SetLeftPage(new(1, "", "One day", place));
            hand.Frame(0.1);
            return hand.Part("left 0").Box.Y - box.Y;
        }
        var (top, middle, bottom) = (At("top"), At("center"), At("bottom"));
        int line = hand.Part("left 0").Box.H;       // the letters' box in a line that is a little higher
        Assert.That(top, Is.InRange(0, line / 2));
        Assert.That(middle, Is.EqualTo((box.H - line) / 2).Within(2));
        Assert.That(bottom, Is.EqualTo(box.H - line - top).Within(2));
    }
}
