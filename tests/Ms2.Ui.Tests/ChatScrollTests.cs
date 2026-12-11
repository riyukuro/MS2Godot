using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The chat window's log scrolls: the wheel over the log, the scroll bar (thumb drag, arrows, track), and a new line
/// keeping the view where it is unless it was at the end (needs MS2_DATA).</summary>
[DataFixture]
public class ChatScrollTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static KeyTable keys { get => keysBySet.Value; set => keysBySet.Value = value; }
    static readonly PerDataSet<KeyTable> keysBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();
    static GameTables tables { get => tablesBySet.Value; set => tablesBySet.Value = value; }
    static readonly PerDataSet<GameTables> tablesBySet = new();

    static UiModel Model()
    {
        if (packs == null)
        {
            var d = DataSets.Dir();
            packs = TestData.Packs(d);
            src = TestData.Movies(packs);
            tables = GameTables.Shared(packs, "en");
            keys = new KeyTable(packs, "en");
        }
        var m = new UiModel(tables) { Keys = keys };
        UiFixture.Apply(m);
        m.HasLocalPlayer = true;
        m.Player.Name = "Me";
        m.ServerTime = () => new DateTime(2026, 1, 1, 9, 5, 0);
        return m;
    }

    static (MessengerController c, UiHost h) ChatWindow()
    {
        var m = Model();
        var log = new MessengerBrowser { Model = m };
        var c = new MessengerController(m.Tables.DefaultMessengers[0], "messengerdialog0.xml", true, log);
        var (rt, p) = src.Open(c.Movie, r => { r.Budget = 20_000_000; r.FixedWallClock = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc); });
        p.StageW = 1920; p.StageH = 1080;
        var h = new UiHost(p, c, m);
        Assert.That(h.Load(), Is.True, string.Join("; ", rt.Errors));
        for (int i = 0; i < 30; i++) p.Tick();
        return (c, h);
    }

    static double N(UiHost h, object o, string name) => Rt.ToNumber(h.Get(o, name));

    static (double X, double Y) Center(UiHost h, object parent, string child)
    {
        var o = (AsDisplayObject)h.Get(parent, child);
        var b = o.GetBounds(o);
        return o.LocalToGlobal(b.X + b.W / 2, b.Y + b.H / 2);
    }

    /// <summary>A chat window with a long log in the shown tab: its output field, the field and the scroll bar.</summary>
    static (MessengerController c, UiHost h, AsObject output, object tf, AsObject bar) Filled(int lines = 80)
    {
        var (c, h) = ChatWindow();
        var output = (AsObject)h.Child("m_textOutput");
        for (int i = 0; i < lines; i++) c.AppendLine("line " + i + "<br>", 0);
        for (int i = 0; i < 5; i++) h.Player.Tick();
        return (c, h, output, h.Get(output, "textField"), (AsObject)h.Child("m_scrollBar"));
    }

    static double ScrollV(UiHost h, object tf) => N(h, tf, "scrollV");

    static void Press(UiHost h, double x, double y)
    {
        h.Player.MouseMove(x, y);
        h.Player.MouseButton(true);
        h.Player.Tick();
    }

    static void Release(UiHost h)
    {
        h.Player.MouseButton(false);
        h.Player.Tick();
    }

    [Test]
    [GameData]
    public void LongLogStartsAtItsEndWithTheThumbDown()
    {
        var (_, h, output, tf, bar) = Filled();
        Assert.That(N(h, tf, "numLines"), Is.GreaterThan(N(h, tf, "bottomScrollV") - N(h, tf, "scrollV") + 1), "more lines than fit");
        Assert.That(ScrollV(h, tf), Is.EqualTo(N(h, tf, "maxScrollV")));
        Assert.That(N(h, output, "position"), Is.EqualTo(N(h, tf, "maxScrollV")));
        Assert.That(N(h, bar, "position"), Is.EqualTo(N(h, tf, "maxScrollV")), "the bar follows the field");
        Assert.That(h.RT.Errors, Is.Empty);
    }

    [Test]
    [GameData]
    public void LinesOfAppendedTextAreTheLinesALayoutFromScratchMakes()
    {
        // DocView::Format (sfr_render_03b.cpp:2282) keeps the lines of a paragraph that did not change; the field keeps its
        // paragraphs' lines the same way. Long lines wrap, short ones do not, some are equal, one is empty.
        var (c, h) = ChatWindow();
        var output = (AsObject)h.Child("m_textOutput");
        var tf = h.Get(output, "textField");
        for (int i = 0; i < 60; i++)
        {
            string body = i % 4 == 0 ? "a long line number " + i + " that is wide enough to need a second line and then a third one in the window of the chat"
                : i % 7 == 0 ? "same" : i % 11 == 0 ? "" : "line " + i;
            c.AppendLine(body + "<br>", 0);
            Assert.That(N(h, tf, "numLines"), Is.GreaterThan(0));     // the lines are asked for after each line, as the window does
        }
        List<(string, int, int)> Lines() => Enumerable.Range(0, (int)N(h, tf, "numLines"))
            .Select(i => ((string)h.Invoke(tf, "getLineText", i), (int)Rt.ToNumber(h.Invoke(tf, "getLineOffset", i)), (int)Rt.ToNumber(h.Invoke(tf, "getLineLength", i)))).ToList();
        var kept = Lines();
        h.Set(tf, "wordWrap", false);       // the kept paragraphs belong to the wrapping they were made at
        Assert.That(N(h, tf, "numLines"), Is.LessThan(kept.Count), "unwrapped");
        h.Set(tf, "wordWrap", true);
        var fresh = Lines();
        Assert.That(kept.Count, Is.GreaterThan(60), "the long lines wrapped");
        Assert.That(kept, Is.EqualTo(fresh));
        Assert.That(h.RT.Errors, Is.Empty);
    }

    [Test]
    [GameData]
    public void WheelOverTheLogScrollsItAndTheBarFollows()
    {
        // TextField::OnMouseWheelEvent (sfr_gfx_03e.cpp:915): the view moves up by the wheel's delta, within 1 .. maxScrollV
        var (_, h, output, tf, bar) = Filled();
        double max = N(h, tf, "maxScrollV");
        var (gx, gy) = ((AsDisplayObject)output).LocalToGlobal(20, 20);
        h.Player.MouseMove(gx, gy);
        h.Player.Wheel(3);
        h.Player.Tick();
        Assert.That(ScrollV(h, tf), Is.EqualTo(max - 3));
        Assert.That(N(h, output, "position"), Is.EqualTo(max - 3), "the text area's position follows the field");
        Assert.That(N(h, bar, "position"), Is.EqualTo(max - 3), "so does the scroll bar");
        h.Player.Wheel(-1);
        Assert.That(ScrollV(h, tf), Is.EqualTo(max - 2));
        for (int i = 0; i < 40; i++) h.Player.Wheel(3);
        Assert.That(ScrollV(h, tf), Is.EqualTo(1), "stops at the first line");
        for (int i = 0; i < 40; i++) h.Player.Wheel(-3);
        Assert.That(ScrollV(h, tf), Is.EqualTo(max), "stops at the last position");
        Assert.That(h.RT.Errors, Is.Empty);
    }

    [Test]
    [GameData]
    public void WheelOverTheScrollBarScrollsIt()
    {
        // ScrollBar::handleMouseWheel (scaleform.clik.controls.ScrollBar): position - delta * pageScrollSize
        var (_, h, _, tf, bar) = Filled();
        double max = N(h, tf, "maxScrollV");
        var (gx, gy) = Center(h, bar, "track");
        h.Player.MouseMove(gx, gy);
        h.Player.Wheel(1);
        h.Player.Tick();
        Assert.That(ScrollV(h, tf), Is.LessThan(max), "the bar's wheel moved the field up");
        Assert.That(N(h, bar, "position"), Is.EqualTo(ScrollV(h, tf)));
        Assert.That(h.RT.Errors, Is.Empty);
    }

    [Test]
    [GameData]
    public void ThumbDragMovesTheView()
    {
        var (_, h, _, tf, bar) = Filled();
        double max = N(h, tf, "maxScrollV");
        var (tx, ty) = Center(h, bar, "thumb");
        var (_, top) = Center(h, bar, "track");
        double trackTop = ((AsDisplayObject)h.Get(bar, "track")).LocalToGlobal(0, 0).Y;
        Press(h, tx, ty);
        h.Player.MouseMove(tx, trackTop + 2);                // to the top of the track
        h.Player.Tick();
        Release(h);
        Assert.That(ScrollV(h, tf), Is.LessThan(max / 2), "dragged to the top");
        double mid = ScrollV(h, tf);
        var (tx2, ty2) = Center(h, bar, "thumb");
        Press(h, tx2, ty2);
        h.Player.MouseMove(tx2, ty2 + 40);
        h.Player.Tick();
        Release(h);
        Assert.That(ScrollV(h, tf), Is.GreaterThan(mid), "dragged down again");
        Assert.That(N(h, bar, "position"), Is.EqualTo(ScrollV(h, tf)));
        Assert.That(h.RT.Errors, Is.Empty);
    }

    [Test]
    [GameData]
    public void ArrowsAndTrackScrollTheView()
    {
        var (_, h, _, tf, bar) = Filled();
        double max = N(h, tf, "maxScrollV");
        var (ux, uy) = Center(h, bar, "upArrow");
        Press(h, ux, uy);
        Release(h);
        Assert.That(ScrollV(h, tf), Is.EqualTo(max - 1), "the up arrow: one line");
        var (dx, dy) = Center(h, bar, "downArrow");
        Press(h, dx, dy);
        Release(h);
        Assert.That(ScrollV(h, tf), Is.EqualTo(max), "the down arrow: back");
        // the track above the thumb: a page (trackScrollPageSize) up
        var track = (AsDisplayObject)h.Get(bar, "track");
        var (gx, gy) = track.LocalToGlobal(2, 5);
        Press(h, gx, gy);
        Release(h);
        Assert.That(ScrollV(h, tf), Is.LessThan(max), "the track above the thumb scrolls up");
        Assert.That(h.RT.Errors, Is.Empty);
    }

    [Test]
    [GameData]
    public void NewLineKeepsAScrolledUpViewAndFollowsAtTheEnd()
    {
        // FUN_141a139c0 (uimessenger.cpp:1739): a line appended while the view is at the end stays at the end
        // (ASTextArea::IsScrolledToEnd, astextarea.cpp:44); scrolled up, the view does not move
        var (c, h, output, tf, bar) = Filled();
        c.AppendLine("at end<br>", 0);
        Assert.That(ScrollV(h, tf), Is.EqualTo(N(h, tf, "maxScrollV")), "at the end it follows");
        var (gx, gy) = ((AsDisplayObject)output).LocalToGlobal(20, 20);
        h.Player.MouseMove(gx, gy);
        h.Player.Wheel(10);
        double at = ScrollV(h, tf);
        c.AppendLine("while up<br>", 0);
        c.AppendLine("while up 2<br>", 0);
        for (int i = 0; i < 3; i++) h.Player.Tick();
        Assert.That(ScrollV(h, tf), Is.EqualTo(at), "scrolled up it stays");
        Assert.That(N(h, bar, "position"), Is.EqualTo(at));
        Assert.That(h.RT.Errors, Is.Empty);
    }

    [Test]
    [GameData]
    public void TheBarsRangeFollowsALineAddedWhileScrolledUp()
    {
        // DocView::Format -> View_OnMaxScrollChanged (sfr_gfx_03f.cpp:1050): the field sends scroll, the bar reads the new range
        var (c, h, output, tf, bar) = Filled();
        var (gx, gy) = ((AsDisplayObject)output).LocalToGlobal(20, 20);
        h.Player.MouseMove(gx, gy);
        for (int i = 0; i < 5; i++) h.Player.Wheel(3);
        h.Player.Tick();
        double at = ScrollV(h, tf), max = N(h, tf, "maxScrollV");
        Assert.That(at, Is.LessThan(max));
        double thumb = N(h, h.Get(bar, "thumb"), "height");
        for (int i = 0; i < 4; i++) c.AppendLine("more " + i + "<br>", 0);
        for (int i = 0; i < 3; i++) h.Player.Tick();
        Assert.That(N(h, tf, "maxScrollV"), Is.EqualTo(max + 4));
        Assert.That(N(h, h.Get(bar, "thumb"), "height"), Is.LessThan(thumb), "the bar's range follows: the thumb is smaller");
        Assert.That(ScrollV(h, tf), Is.EqualTo(at), "the view stays");
        Assert.That(h.RT.Errors, Is.Empty);
    }

    /// <summary>
    /// The lines a field shows at its scroll position, drawn by its label at <paramref name="labelScale"/> field units per label
    /// pixel with a line box of <paramref name="box"/> label pixels (the label font's height at its ramp size): each line at the
    /// client's line advance (ParagraphFormatter::FinalizeLine, sfr_render_03b.cpp:1743: IRound(lineHeight + leading) twips) and
    /// the last shown line's box inside the text rect (the field less its 2 px gutters, TextClip), as the client keeps every line
    /// it shows inside it (LineBuffer::IsLineVisible, sfr_render_04d.cpp:365). The label's shadow is the one TextNode gives it
    /// (<see cref="LabelShadow"/>); the layout's placement (LabelLines.Exact, TextNode.Layout) and who draws the face
    /// (LabelLines.FaceByLine, TextNode.AlignLine: LineFace at the layout's places, or the label at its truncated ones) decide
    /// where the lines are drawn.
    /// </summary>
    internal static void AssertDrawnLinesFit(UiHost h, object tf, double labelScale, double box)
    {
        var f = (AsTextField)tf;
        int first = (int)N(h, tf, "scrollV") - 1, last = (int)N(h, tf, "bottomScrollV") - 1, count = (int)N(h, tf, "numLines");
        var lm = h.Invoke(tf, "getLineMetrics", last);
        double height = N(h, lm, "height"), advance = Math.Floor((height + N(h, lm, "leading")) * 20 + 0.5) / 20;
        float spacing = LabelLines.Spacing(advance, labelScale, (float)box);
        var (outline, shadowSize, shadowAlpha) = LabelShadow(f);
        bool exact = LabelLines.Exact(outline, shadowSize, shadowAlpha);
        bool byLine = LabelLines.FaceByLine(outline, shadowSize, shadowAlpha, count, spacing, 0);
        double laid = LabelLines.Pitch(box / 2, box / 2, (float)box, spacing, exact) * labelScale;
        double drawn = byLine ? laid : LabelLines.Pitch(box / 2, box / 2, (float)box, spacing, exact: false) * labelScale;
        Assert.That(laid, Is.EqualTo(drawn).Within(1e-3), $"scale {labelScale}: the layout (caret, fit) places the lines where they are drawn");
        double top = 0;
        for (int i = first; i < last; i++)
        {
            Assert.That(drawn, Is.EqualTo(advance).Within(1e-3), $"line {i} at scale {labelScale}: drawn pitch against the client's advance");
            top += drawn;
        }
        Assert.That(top + height, Is.LessThanOrEqualTo(f.Box.H - 4 + 1e-6), $"the last shown line ({last}) ends inside the text rect");
    }

    /// <summary>
    /// The outline size, shadow size and shadow alpha of the label TextNode draws <paramref name="tf"/> with: a new LabelSettings
    /// (Godot's defaults: shadow size 1, a transparent shadow) unless the field or a clip above it is placed with a glow or drop
    /// shadow, which TextNode.ApplyFilters takes (MovieClipNode: a clip's filters go to the text in it) with shadow size 0 and the
    /// shadow's colour, transparent for a blurred one (its GlyphShadow draws it).
    /// </summary>
    internal static (int Outline, int ShadowSize, float ShadowAlpha) LabelShadow(AsTextField tf)
    {
        for (AsDisplayObject d = tf; d != null; d = d.Parent)
            if (d.PlaceFilters is { } fa)
                foreach (var fl in fa)
                    if ((string)fl?["type"] is "glow" or "dropShadow")
                        return (0, 0, (double?)fl["blurX"] > 0 ? 0f : 1f);
        return (0, 1, 0f);
    }

    /// <summary>
    /// GitHub issue #19: the /field reply (two html lines, the last one's underscores below the baseline) after a long line that
    /// wraps, at the bottom of the log, at the chat label's scale and line box at 1280x720, 1600x900 and 1920x1080: the field
    /// scrolled to its end shows the reply's last line as its last line, and the label draws every shown line at the field's
    /// advance, so the last one stays inside the log.
    /// </summary>
    [GameData]
    [TestCase(1.0, 25.0)]
    [TestCase(0.8888889, 28.125)]
    [TestCase(0.72727275, 34.375)]
    public void FieldReplyAfterAWrappedLineEndsInsideTheLogAtTheBottom(double labelScale, double box)
    {
        var (c, h) = ChatWindow();
        var b = c.Browser;
        var output = (AsObject)h.Child("m_textOutput");
        var tf = h.Get(output, "textField");
        void Add(string html)
        {
            b.AddSystemLine(html, TalkKind.SystemNotice);
            b.Process(); c.Process(); h.Player.Tick(); h.Player.Tick();
        }
        for (int i = 0; i < 8; i++) Add("System line " + i);
        Add("A long message that goes on and on so that it has to wrap in the chat window more than once, and then once more again.");
        Add("<b>Map:</b> 2000062, <b>Channel:</b> 1 <b>RoomId:</b> 0, \n<b>XBlock:</b>(02000062_mt_lith)");
        int lines = (int)N(h, tf, "numLines");
        Assert.That(ScrollV(h, tf), Is.EqualTo(N(h, tf, "maxScrollV")), "the log follows the new lines to its end");
        Assert.That(N(h, tf, "bottomScrollV"), Is.EqualTo(lines), "the last line is shown");
        Assert.That(h.Invoke(tf, "getLineText", lines - 1)?.ToString(), Does.Contain("XBlock"));
        Assert.That(ScrollV(h, tf), Is.GreaterThan(1), "the log is taller than the field");
        Assert.That(LabelShadow((AsTextField)tf).ShadowSize, Is.EqualTo(0), "the log is placed with a shadow filter");
        AssertDrawnLinesFit(h, tf, labelScale, box);
        Assert.That(h.RT.Errors, Is.Empty);
    }

    /// <summary>
    /// The browser's pending lines go to the output in one appendHtml per window: the output shows the html, the text, the
    /// lines and the scroll that appending them one by one shows, at the end of the log (it follows them) and scrolled up
    /// (it stays), with lines of a kind the tab hides among them.
    /// </summary>
    [GameData]
    [TestCase(true)]
    [TestCase(false)]
    public void PendingLinesAppendedTogetherShowWhatOneByOneShows(bool atEnd)
    {
        var (a, ha) = ChatWindow();
        var (b, hb) = ChatWindow();
        var oa = (AsObject)ha.Child("m_textOutput");
        var ob = (AsObject)hb.Child("m_textOutput");
        int seq = 0;
        for (int round = 0; round < 24; round++)
        {
            for (int i = 0; i < 1 + round % 4; i++, seq++)
                a.Browser.AddSystemLine($"<font color='#ffd24c'>[{seq}]</font> Player{seq % 5}: a chat line long enough to wrap in the window once or twice, number {seq * 37}",
                    seq % 7 == 3 ? TalkKind.Meso : TalkKind.SystemNotice);
            var pending = a.Browser.Pending.ToList();
            a.Browser.Process();
            foreach (var l in pending) b.AppendLine(l.Msg, l.Kind);
            a.Process(); b.Process();
            ha.Player.Tick(); hb.Player.Tick();
            if (round == 12 && !atEnd) { ha.Set(oa, "position", 2); hb.Set(ob, "position", 2); ha.Player.Tick(); hb.Player.Tick(); }
        }
        var (ta, tb) = ((AsTextField)ha.Get(oa, "textField"), (AsTextField)hb.Get(ob, "textField"));
        Assert.That(ta.htmlText, Is.EqualTo(tb.htmlText));
        Assert.That(ta.text, Is.EqualTo(tb.text));
        Assert.That(ta.numLines, Is.EqualTo(tb.numLines));
        Assert.That(ta.maxScrollV, Is.GreaterThan(2), "the log is taller than the field");
        Assert.That(ta.maxScrollV, Is.EqualTo(tb.maxScrollV));
        Assert.That(ta.scrollV, Is.EqualTo(tb.scrollV));
        Assert.That(N(ha, oa, "position"), Is.EqualTo(N(hb, ob, "position")));
        Assert.That(N(ha, oa, "position") == ta.maxScrollV, Is.EqualTo(atEnd));
        Assert.That(ha.RT.Errors, Is.Empty);
    }
}
