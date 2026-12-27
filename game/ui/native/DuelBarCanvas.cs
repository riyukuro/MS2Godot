using System.Globalization;
using Godot;
using Ms2.Ui.Hud;
using Marks = Ms2.Ui.Hud.NativeDuelBar.Marks;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The duel bar, drawn from <see cref="NativeDuelBar"/>. The fills are drawn once and show a part of themselves; a digit that turns is
/// drawn once for its turn, whose frames only move what covers it. The pictures, their places and the text formats come from the
/// player's own movie file.
/// </summary>
public sealed partial class DuelBarCanvas : NativeWindowCanvas
{
    public const string Movie = "uinpcduelhpbardialog";
    const string Root = "UINpcDuelHPBarDialog", Timer = Root + "/m_timer", Below = "m_rightHP_BG", BarCount = "m_rightBarCount", JobIcon = "m_leftJobIcon",
        Colours = "m_hpBar", EdgeLight = "m_line", Digit = Timer + "/t1";
    static readonly string[] Turning = { "t1", "t2", "t3", "t4" };
    const int Steps = NativeDuelBar.Steps;
    /// <summary>The fills' width; the movie's boxes over them begin a pixel left of and above the bars.</summary>
    const float Wide = 309, Before = 1, High = 42, Least = 1;
    /// <summary>The light stands this much behind a fill's edge.</summary>
    const float LeftLight = 7, RightLight = 5;
    /// <summary>A digit's plate: where the turning number's upper half ends is measured from its box, which is so high.</summary>
    const float PlateHigh = 42, PlateX = -3, PlateWide = 35, PlateY = 2;
    /// <summary>A picture of the fight stands between the bar's middle and the fill.</summary>
    const float PictureSize = 70;

    sealed class DigitLook
    {
        public DrawLayer Upper, Lower, UpperText, LowerText, Shade, Line;
        public LayerTrack ShadeTrack, LineTrack;
        public char Up = '\0', Down = '\0';
    }

    readonly NativeDuelBar bar;
    readonly DigitLook[] digits = new DigitLook[NativeDuelBar.Digits];
    readonly float[] cuts = new float[NativeDuelBar.TurnFrames + 1];
    CutFill leftTrail, left, rightTrail, right;
    DrawLayer leftFace, rightFace, below, texts, marks, bars, mark, clock, clockFront;
    PictureText leftName, rightName, level, barCount;
    PictureText number, numberShown;
    float numberScale = 1;
    bool? busy;

    public DuelBarCanvas(NativeDuelBar bar, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, bar, assets, art, image, missing)
    {
        this.bar = bar;
        Name = "DuelBar";
    }

    // ---- the pictures

    public static void Ask(NativePictures pics)
    {
        for (int i = 0; i < 3; i++) Unnamed(pics, Root, i);
        Texts(pics);
        foreach (string side in new[] { "m_leftHp", "m_leftHpUnder" }) { Unnamed(pics, Root + "/" + side, 0); Light(pics, Root + "/" + side); }
        foreach (string side in new[] { "m_rightHp", "m_rightHpUnder" })
        {
            Light(pics, Root + "/" + side);
            for (int step = 1; step <= Steps; step++) Step(pics, Root + "/" + side, Colours, step);
        }
        for (int step = 1; step <= Steps; step++) Step(pics, Root, Below, step);
        ClockBack(pics, false);
        ClockBack(pics, true);
        ClockFront(pics);
        Number(pics);
        pics.Tracks(Digit);
        foreach (int frame in pics.Timeline(Root + "/" + JobIcon).Labels.Values) pics.Get(Root + "/" + JobIcon, frame);
    }

    /// <summary>One of the pictures without a name, by its place in the clip; the lights are not among them.</summary>
    static NativePicture Unnamed(NativePictures pics, string symbol, int index)
    {
        int n = 0;
        return pics.Part(symbol, "unnamed " + index, (name, _) => string.IsNullOrEmpty(name) && n++ == index, 0, Transform2D.Identity);
    }

    static NativePicture Texts(NativePictures pics) =>
        pics.Part(Root, "texts", static (name, _) => name is "m_leftName" or "m_rightName" or "m_rightLevel" or BarCount, 0, Transform2D.Identity);

    static NativePicture Light(NativePictures pics, string symbol) =>
        pics.TransformOf(symbol, EdgeLight) != null ? Only(pics, symbol, EdgeLight) : Unnamed(pics, symbol, pics.TransformOf(symbol, Colours) == null ? 1 : 0);

    static NativePicture Step(NativePictures pics, string symbol, string part, int step)
    {
        string path = symbol + "/" + part;
        return pics.Get(path, pics.FrameOf(path, "Step" + step.ToString(CultureInfo.InvariantCulture)), part == Below ? Transform2D.Identity : pics.TransformOf(symbol, part) ?? Transform2D.Identity);
    }

    static Transform2D ClockAt(NativePictures pics) => pics.TransformOf(Root, "m_timer") ?? Transform2D.Identity;

    static NativePicture ClockBack(NativePictures pics, bool busy)
    {
        int n = 0;
        return pics.Part(Timer, "plate", (name, _) => string.IsNullOrEmpty(name) && n++ == 0, busy ? pics.FrameOf(Timer, "_busy") : 0, ClockAt(pics));
    }

    static NativePicture ClockFront(NativePictures pics)
    {
        int n = 0;
        return pics.Part(Timer, "front", (name, _) => string.IsNullOrEmpty(name) && n++ > 0, 0, ClockAt(pics));
    }

    static NativePicture Number(NativePictures pics) => pics.Get(Digit + "/num1", 0);

    PictureText Field(NativePicture p, string name)
    {
        foreach (var t in p.Texts) if (t.Name == name) return t;
        pics.Fail("no text field " + name);
        return null;
    }

    Vector2 PlaceOf(string child) => pics.PlaceOf(Root, child) ?? Vector2.Zero;

    // ---- layers

    protected override void Make()
    {
        DrawPicture(NewLayer(), Unnamed(pics, Root, 0), Vector2.Zero);
        (leftFace, rightFace) = (NewLayer(), NewLayer());
        leftTrail = NewFill("m_leftHpUnder");
        left = NewFill("m_leftHp");
        below = NewLayer();
        RenderingServer.CanvasItemSetTransform(below.Id, new Transform2D(0, PlaceOf(Below)));
        rightTrail = NewFill("m_rightHpUnder");
        right = NewFill("m_rightHp");
        leftTrail.Paint(Unnamed(pics, Root + "/m_leftHpUnder", 0));
        left.Paint(Unnamed(pics, Root + "/m_leftHp", 0));
        rightTrail.Paint(Step(pics, Root + "/m_rightHpUnder", Colours, 1));

        texts = NewLayer();
        marks = NewLayer();
        DrawPicture(NewLayer(), Unnamed(pics, Root, 1), Vector2.Zero);
        bars = NewLayer();
        DrawPicture(NewLayer(), Unnamed(pics, Root, 2), Vector2.Zero);
        mark = NewLayer();
        var fields = Texts(pics);
        (leftName, rightName, level, barCount) = (Field(fields, "m_leftName"), Field(fields, "m_rightName"), Field(fields, "m_rightLevel"), Field(fields, BarCount));
        if (barCount?.Turned is { } slant)
        {
            RenderingServer.CanvasItemSetTransform(bars.Id, slant.Place);
            barCount = barCount with { Rect = slant.Box, Scale = Vector2.One, Turned = null };
        }

        clock = NewLayer();
        if (Number(pics).Texts is { Count: > 0 } numbers) number = numbers[0];
        else pics.Fail("no number in the time");
        for (int f = 0; f < cuts.Length; f++) cuts[f] = (pics.PlaceAt(Digit, null, f)?.At.Origin.Y ?? PlateY - PlateHigh) + PlateHigh;
        for (int i = 0; i < digits.Length; i++) digits[i] = NewDigit(ClockAt(pics) * (pics.TransformOf(Timer, Turning[i]) ?? Transform2D.Identity));
        clockFront = NewLayer();
    }

    CutFill NewFill(string side)
    {
        string path = Root + "/" + side;
        return new CutFill(this, PlaceOf(side), Light(pics, path), pics.PlaceOf(path, EdgeLight) ?? Vector2.Zero);
    }

    DigitLook NewDigit(Transform2D at)
    {
        var root = NewLayer();
        RenderingServer.CanvasItemSetTransform(root.Id, at);
        var d = new DigitLook { Upper = NewLayer(root), Lower = NewLayer(root) };
        foreach (var half in new[] { d.Upper, d.Lower }) RenderingServer.CanvasItemSetClip(half.Id, true);
        (d.UpperText, d.LowerText) = (NewLayer(d.Upper), NewLayer(d.Lower));
        numberScale = at.X.X;       // the time stands larger than its clip: its letters are made as large as they show
        foreach (var part in pics.Tracks(Digit).Parts)
        {
            if (part.Name != null || part.Pictures == null || part.First == 0) continue;
            var l = NewLayer(root);
            DrawPicture(l, part.Pictures[0], Vector2.Zero);
            var track = new LayerTrack(l, part);
            if (d.Shade == null) (d.Shade, d.ShadeTrack) = (l, track); else (d.Line, d.LineTrack) = (l, track);
        }
        if (d.Line == null) pics.Fail("no line over the time's numbers");
        return d;
    }

    // ---- drawing

    protected override void Fill()
    {
        var what = bar.TakeMarks();
        if ((what & Marks.Pictures) != 0)
        {
            DrawFace(leftFace, "m_leftProfile", bar.LeftPicture);
            DrawFace(rightFace, "m_rightProfile", bar.RightPicture);
        }
        if ((what & Marks.Left) != 0)
        {
            ShowLeft(leftTrail, bar.Left.Trail);
            float edge = ShowLeft(left, bar.Left.Front);
            left.Light(bar.Left.Runs, MathF.Ceiling(edge + LeftLight));
        }
        if ((what & Marks.Bars) != 0) DrawBars();
        if ((what & Marks.Right) != 0)
        {
            ShowRight(rightTrail, bar.Right.Trail);
            float edge = ShowRight(right, bar.Right.Front);
            right.Light(bar.Right.Runs, MathF.Ceiling(edge + RightLight));
        }
        if ((what & Marks.Texts) != 0) DrawTexts();
        if ((what & Marks.Time) != 0) DrawTime(what == Marks.All);
        bar.Drawn();
    }

    void DrawFace(DrawLayer l, string child, string picture) => DrawIcon(l, new Rect2(PlaceOf(child), PictureSize, PictureSize), picture);

    static float ShowLeft(CutFill fill, double share)
    {
        float from = Math.Min(Wide - Least, Wide * (1 - (float)share)) - (share >= 1 ? Before : 0);
        fill.Show(new Rect2(from, -Before, Wide - from, High));
        return from;
    }

    static float ShowRight(CutFill fill, double share)
    {
        float wide = Math.Max(Least, Wide * (float)share);
        fill.Show(new Rect2(-Before, -Before, wide, High));
        return wide - Before;
    }

    void DrawBars()
    {
        below.Clear();
        bars.Clear();
        if (bar.Bar < 1) return;
        right.Paint(Step(pics, Root + "/m_rightHp", Colours, NativeDuelBar.StepOf(bar.Bar)));
        if (bar.Bar > 1) DrawPicture(below, Step(pics, Root, Below, NativeDuelBar.StepOf(bar.Bar - 1)), Vector2.Zero);
        DrawTextWithin(bars, barCount, bar.BarText, Vector2.Zero, barCount.Rect.Size.X - 4);
    }

    void DrawTexts()
    {
        texts.Clear();
        marks.Clear();
        mark.Clear();
        DrawTextWithin(texts, leftName, bar.LeftName, Vector2.Zero, leftName.Rect.Size.X - 4);
        DrawRich(texts, rightName, bar.RightName, Vector2.Zero, shrinks: true);
        string path = Root + "/" + JobIcon;
        if (pics.Timeline(path).Labels.TryGetValue("_" + bar.Job.ToString(CultureInfo.InvariantCulture), out int job)) DrawPicture(marks, pics.Get(path, job), PlaceOf(JobIcon));
        if (bar.Level > 0) DrawTextWithin(mark, level, bar.Level.ToString(CultureInfo.InvariantCulture), Vector2.Zero, level.Rect.Size.X - 4);
    }

    void DrawDigit(DrawLayer l, ReadOnlySpan<char> digit)
    {
        DrawLive(l, numberShown ??= number with { Rect = new(number.Rect.Position * numberScale, number.Rect.Size * numberScale), Scale = number.Scale * numberScale }, digit, scale: 1 / numberScale);
    }

    void DrawTime(bool again)
    {
        if (busy != bar.Busy || again)
        {
            busy = bar.Busy;
            clock.Clear();
            DrawPicture(clock, ClockBack(pics, bar.Busy), Vector2.Zero);
            clockFront.Clear();
            var front = ClockFront(pics);
            DrawPicture(clockFront, front, Vector2.Zero);
            foreach (var t in front.Texts) DrawText(clockFront, t, t.Initial, Vector2.Zero, whole: true);
        }
        Span<char> one = stackalloc char[1];
        for (int i = 0; i < digits.Length; i++)
        {
            var (look, d) = (digits[i], bar.Time[i]);
            bool turns = d.Frame > 0;
            char down = turns ? d.Was : d.Now, up = turns ? d.Now : '\0';
            if (down != look.Down || again) { one[0] = look.Down = down; DrawDigit(look.LowerText, one); }
            if (up != look.Up || again) { one[0] = look.Up = up; DrawDigit(look.UpperText, turns ? one : default); }
            float cut = turns ? cuts[d.Frame] : PlateY;
            RenderingServer.CanvasItemSetVisible(look.Upper.Id, turns);
            if (turns) RenderingServer.CanvasItemSetCustomRect(look.Upper.Id, true, new Rect2(PlateX, cut - PlateHigh, PlateWide, PlateHigh));
            RenderingServer.CanvasItemSetCustomRect(look.Lower.Id, true, new Rect2(PlateX, cut, PlateWide, Math.Max(0, PlateY + PlateHigh - cut)));
            look.ShadeTrack?.Show(d.Frame);
            look.LineTrack?.Show(d.Frame);
        }
    }
}
