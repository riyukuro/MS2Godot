using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.World;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>The story book viewer: every kind of paper, its turns by a press, a key and a finger.</summary>
sealed class CartoonCase : TableCase
{
    public override string MovieField => "cartoonMovie";
    public override string ControllerField => "cartoon";
    public override Type Page => typeof(PhoneCartoonWindow);
    CartoonDialogController C => (CartoonDialogController)D.Controller;
    StoryBookTable Books => Model.Tables.StoryBooks;
    int book;

    /// <summary>The longest book of a kind.</summary>
    int Of(int type) => Books.Ids.Where(id => Books.GetData(id).Type == type).OrderByDescending(Books.GetMaxPage).ThenBy(id => id).FirstOrDefault();

    public override void Prepare()
    {
        book = Of(StoryBookTable.Book);
        D.Check(book != 0 && Books.GetMaxPage(book) > 2, "the data has a book to turn the pages of");
    }

    public override void Open() => D.Call("StoryBookPacket", book);

    /// <summary>The movie's point lies left of and above its paper.</summary>
    public override Vector2 MovieCorner => new((float)CartoonWindow.PaperOf(Books.GetData(book).Type).X, (float)CartoonWindow.PaperOf(Books.GetData(book).Type).Y);

    /// <summary>The movie stands to the right of the middle.</summary>
    public override bool OwnMiddle => true;

    async Task Fresh(int id)
    {
        book = id;
        // the last one stands where its movie does by now, and another kind keeps the middle of the one before
        C?.CloseAtOnce();
        await D.Seconds(0.3);
        await D.OpenIt();
        await D.Seconds(Settles);
        D.StandAsTheMovie(D.Original, id);
    }

    void Turn(bool prev) => C.OnCallback(prev ? CartoonView.Prev : CartoonView.Next, Array.Empty<object>());

    public override async Task Pictures()
    {
        int first = book;
        await D.Look("first");
        if (!ProgressWindowCheck.Phone)
        {
            var p = CartoonWindow.PaperOf(StoryBookTable.Book);
            foreach (var (name, y) in new[] { ("close", 119), ("prev", 557), ("next", 655) })
            {
                await D.On(p.ButtonX - p.X + 41, y - p.Y, false);
                await D.Seconds(0.5);
                await D.Look("over-" + name, aside: false);
            }
        }
        while (C.Book.Page < Books.GetMaxPage(book)) Turn(false);
        await D.Seconds(0.5);
        await D.Look("last");
        foreach (int type in new[] { StoryBookTable.Sketchbook, StoryBookTable.Magazine, StoryBookTable.AdPaper })
        {
            if (Of(type) is not (> 0 and var id)) { D.Check(false, $"the data has a book of kind {type}"); continue; }
            await Fresh(id);
            await D.Look("kind" + type);
        }
        // no book of the data has words: the places they would stand at
        await Fresh(first);
        // white on a white picture is not to be measured: the page for fingers shows them on its own dark ground
        string picture = ProgressWindowCheck.Phone ? "" : Books.GetData(first).Pages[1].Image;
        foreach (string place in new[] { "top", "center", "bottom", "middle" })
        {
            var v = (ICartoonPages)C;
            v.RemoveAll();
            v.SetLeftPage(new(1, picture, "Once upon a time there was a mushroom. It lived in a wood beside a small town.", place));
            v.SetRightPage(new(2, picture, "One day it went to see the town.", place));
            await D.Seconds(0.3);
            await D.Look("words-" + place);
        }
        await Fresh(first);
    }

    bool Shows(int page) => C.Book.Page == page && C.Native.Left?.Number == page - 1 && C.Native.Right?.Number == page;

    public override async Task Mouse(PlacedWindow window)
    {
        await D.Click(CartoonSpot.Prev);
        D.Check(Shows(2), "the way back does nothing on the first pages");
        await D.Click(CartoonSpot.Next);
        D.Check(Shows(4), "a click turns once");
        await D.Click(CartoonSpot.Prev);
        D.Check(Shows(2), "and back");
        await D.Press(Key.Pagedown);
        D.Check(Shows(4) && !C.Native.NextHeld, "Page Down turns and lets the button go");
        await D.Press(Key.Pageup);
        D.Check(Shows(2) && !C.Native.PrevHeld, "Page Up turns back");
        await D.Press(Key.Pageup);
        D.Check(Shows(2), "and no further");
        await D.Click(CartoonSpot.Close);
        await D.Seconds(0.5);
        D.Check(!D.IsOpen && D.Field<CartoonBook>("cartoonBook").BookId == 0, "the way out shuts the book");
        await Fresh(book);
    }

    public override async Task Fingers(PhoneWindow page)
    {
        var w = (PhoneCartoonWindow)page;
        await D.Tap(w.Page, "prev");
        D.Check(Shows(2), "the way back does nothing on the first pages");
        await D.Tap(w.Page, "next");
        D.Check(Shows(4), "a tap turns once");
        await D.Tap(w.Page, "left");
        D.Check(Shows(4), "a tap on a page turns nothing");
        await D.Tap(w.Page, "prev");
        D.Check(Shows(2), "and back");
    }
}
