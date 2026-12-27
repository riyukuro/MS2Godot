using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;
using Spot = Ms2.Ui.Hud.NativeChapterBook.Spot;

namespace Ms2Godot.Tests;

/// <summary>The page of a story chapter: whole on every screen, on a phone within the part that is seen and pressed everywhere, its button
/// large enough for a finger and taken once, a long story read to its end, and the page in the other form when the option is switched.</summary>
public partial class FieldTalkDriver
{
    async Task Book()
    {
        var tables = ((Ms2.Ui.UiModel)Get("hudModel")).Tables;
        var books = tables.ChapterBooks.Books.ToList();
        int two = books.First(b => b.Prologue != 0 && b.Rewards.Count > 1).Id, full = books.OrderByDescending(b => tables.ChapterBookDesc(b.Id)?.Length ?? 0).First().Id;
        Mode(false);
        await Seconds(.5);
        await Page("name", two, false, 3.5);
        Gone();
        await Page("book", two, true, 4);
        // while it stands the option goes to the movie's form and back
        Mode(true);
        await Seconds(.5);
        Check(hud.ChapterBookUp && Now().Native == null, "book: the movie does not take over");
        Mode(false);
        for (int i = 0; i < 20 && Now().Native?.Takes(Spot.Ok) != true; i++) await Seconds(.5);
        Check(hud.ChapterBookUp && Now().Native?.Shown != null, "book: ours does not come back");
        await Press();
        await Page("long", full, true, 4);
        if (Now().Native is { } part && part.Scroll.Last > 0)
        {
            for (int i = 0; i < 60 && part.Scroll.First < part.Scroll.Last; i++) await Tap(Box(part, Spot.Down).GetCenter());
            Check(part.Scroll.First == part.Scroll.Last, $"book: the story stops at line {part.Scroll.First} of {part.Scroll.Last}");
            using var end = await Shot();
            Save(end, "book-long-end");
        }
        await Press();

        // the option switched while a page leaves: it goes, and does not come again
        await Page("last", two, true, 4);
        await Tap(Box(Now().Native, Spot.Ok).GetCenter());
        Check(Now().Native?.Leaving == true, "book: a tap does not send it away");
        Mode(true);
        for (int i = 0; i < 20 && (i == 0 || hud.ChapterBookUp); i++) await Seconds(1.5);
        Check(!hud.ChapterBookUp, "book: the option brings back a page that was leaving");
        Mode(false);
        await Seconds(.5);

        ChapterBookController Now() => (ChapterBookController)Get("chapterBook");
        MovieDialog Dialog() => (MovieDialog)Get("chapterBookMovie");
        Rect2 Box(NativeChapterBook part, Spot spot) => part.PlaceOf(spot) is var b ? OnScreen(Dialog(), b.X, b.Y, b.W, b.H) : default;
        void Gone() { if (hud.ChapterBookUp) { var d = Dialog(); typeof(HudScene).GetField("chapterBookMovie", Private)!.SetValue(hud, null); d.Host.Unload(); d.QueueFree(); } }

        async Task Page(string name, int id, bool epilogue, double seconds)
        {
            typeof(HudScene).GetMethod("ShowChapterBook", Private, null, [typeof(int), typeof(bool)], null)!.Invoke(hud, [id, epilogue]);
            await Seconds(seconds);
            // a slow machine draws fewer pictures than the page has: it is open when its button takes a press
            for (int i = 0; epilogue && i < 60 && Now()?.Native is { Shown: not null } opening && !opening.Takes(Spot.Ok); i++) await Seconds(.5);
            using (var all = await Shot()) Save(all, "book-" + name);
            if (Now()?.Native is not { Shown: not null } part) { Fail($"book {name}: it does not show"); return; }
            Check(part.Phone == Phone, $"book {name}: phone form {part.Phone}");
            var screen = GetViewport().GetVisibleRect();
            Check(Box(part, Spot.Ground).Grow(1).Encloses(screen), $"book {name}: its ground {Box(part, Spot.Ground)} leaves some of the screen");
            if (!epilogue) return;
            var ok = Box(part, Spot.Ok);
            Say($"book {name}: scale {part.Seat.Scale:0.00}, button {ok}, story lines {part.Scroll.Last} further");
            Check(screen.Encloses(ok), $"book {name}: its button {ok} leaves the screen");
            for (int i = 0; i < part.Shown.Rewards.Count; i++)
            {
                float size = CanvasOf<ChapterBookCanvas>(Dialog())?.RewardSize(i, part.Shown.Rewards[i].Name) ?? 0;
                Say($"book {name}: reward {i} is drawn {size:0.00} times as large");
                Check(size >= Math.Min(TextGrown, 1.2f), $"book {name}: the name of reward {i} does not follow the text size");
            }
            if (!Phone) return;
            float press = ok.Size.Y * (float)(NativeChapterBook.PhoneOkPress.H / part.Box(Spot.Ok).H) / Layout.PxPerMm;
            Say($"book {name}: its button is {ok.Size / Layout.PxPerMm} mm, and {press:0.0} mm high for a finger");
            Check(press >= 6.9f && ok.Size.Y >= 5.5f * Layout.PxPerMm, $"book {name}: its button is too small");
        }

        async Task Press()
        {
            int heard = 0;
            var before = UiSound.Requested;
            UiSound.Requested = (n, a) => { if (n.StartsWith("Chapterbook", StringComparison.OrdinalIgnoreCase)) heard++; before?.Invoke(n, a); };
            try
            {
                var at = Box(Now().Native, Spot.Ok).GetCenter();
                await Tap(at);
                await Tap(at);
                for (int i = 0; i < 20 && (i == 0 || hud.ChapterBookUp); i++) await Seconds(1.5);
            }
            finally { UiSound.Requested = before; }
            Check(heard == 1, $"book: its button was taken {heard} times");
            Check(!hud.ChapterBookUp, "book: it does not go");
        }
    }
}
