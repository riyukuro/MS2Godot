using Ms2.Formats.Options;
using Ms2.Ui.Pad;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

/// <summary>The quest postbox drawn by the engine (<see cref="NativeWindowHost"/>), over <see cref="QuestPostBoxDialogController"/>:
/// a click on a row reaches it as the movie's callback does.</summary>
public sealed class QuestPostHost : NativeWindowHost
{
    public readonly QuestPostWindow Window;
    readonly QuestPostBoxDialogController controller;

    public QuestPostHost(QuestPostBoxDialogController controller) : this(controller, new QuestPostWindow()) { }

    QuestPostHost(QuestPostBoxDialogController controller, QuestPostWindow window)
        : base(controller.Movie, window, GuildWindowHost.StageWidth, GuildWindowHost.StageHeight)
    {
        (this.controller, Window) = (controller, window);
        window.Opening = Build;
        window.CloseAsked = () => Send("onCloseDialog");
        window.Picked = quest => Send("onSelectPost", (uint)quest);
        window.WindowDrag = () => { if (!window.Fingers) StartWindowDrag(); };
        window.WindowDrop = StopWindowDrag;
        window.Scroll.ScrollSpeed = () => controller.Host?.Model.EffectiveUiScrollSpeed ?? UiScrollOptions.DefaultStep;
        controller.Native = window;
    }

    public override void Release()
    {
        if (controller.Native == Window) controller.Native = null;
    }

    protected override (double Width, double Height, double BarWidth, double BarHeight) Sizes =>
        (QuestPostWindow.Width, QuestPostWindow.Height, QuestPostWindow.Width, QuestPostWindow.BarHeight);
    protected override bool BarAt(double x, double y) => Window.HitTest(x, y).Part == QuestPostPart.Bar;

    /// <summary>The window's box on its stage where it stands when it does not move.</summary>
    public (double X, double Y, double Width, double Height) RestBox => (Rest.X, Rest.Y, QuestPostWindow.Width, QuestPostWindow.Height);

    protected override WindowLook? Finds(double x, double y)
    {
        double row = Window.WheelRow(x, y);
        switch (Window.HitTest(x, y).Part)
        {
            case QuestPostPart.None or QuestPostPart.Panel or QuestPostPart.Bar: return new(FingerHit.None, FingerSpot.Plain, row);
            case >= QuestPostPart.ScrollUp and <= QuestPostPart.ScrollTrack and var p:
                return new(Window.Takes(p) ? FingerHit.Target : FingerHit.None, FingerSpot.Handle);
            default: return new(FingerHit.Target, FingerSpot.Plain, row);
        }
    }

    // ---- the pad

    static QuestPostHit HitOf(in PadPart p) => new((QuestPostPart)p.Kind, p.Index);

    protected override bool HasPadPlaces => true;
    protected override void PadPlaces(PadParts into)
    {
        into.Begin();
        for (int i = 0; i < Window.ShownRows && Window.Scroll.First + i < Window.Rows.Count; i++) Part(QuestPostPart.Row, Window.Scroll.First + i, Window.RowBox(i));
        into.Begin();
        Part(QuestPostPart.Close, 0, Window.Close);

        void Part(QuestPostPart part, int i, in ChatRect at) => into.Add(part, i, at.X, at.Y, at.W, at.H);
    }
    protected override (int Kind, int Index) PadFirst => Window.Rows.Count > 0 ? ((int)QuestPostPart.Row, Window.Scroll.First) : ((int)QuestPostPart.Close, 0);
    protected override long PadThing(in PadPart p) => (QuestPostPart)p.Kind == QuestPostPart.Row && p.Index < Window.Rows.Count ? Window.Rows[p.Index].Quest : 0;
    protected override void PadLight(in PadPart p) => Window.MouseMove(p.MiddleX, p.MiddleY);
    protected override string PadWord(in PadPart p) => (QuestPostPart)p.Kind == QuestPostPart.Close ? PadOwn("close") : PadOwn("choose");
    protected override void PadPress(in PadPart p, PadMenu menu) => Window.Click(HitOf(p));
    protected override string PadItemSlot(in PadPart p) => null;
    protected override bool PadScroll(in PadPart p, int rows)
    {
        int first = Window.Scroll.First;
        Window.Scroll.MoveTo(first + rows);
        return Window.Scroll.First != first;
    }
}
