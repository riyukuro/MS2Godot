using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>The stage side of <see cref="MailNoteWindow"/>: it takes the mouse on its button, and on the note while that shows.</summary>
public sealed class MailNoteHost : PlacedWindowHost
{
    public readonly MailNoteWindow Window;
    AsSprite button;

    public MailNoteHost(SystemMailNotifyDialogController controller, MailNoteRoom? room = null) : this(controller, new MailNoteWindow(new MailNoteView(), room)) { }

    MailNoteHost(SystemMailNotifyDialogController controller, MailNoteWindow window) : base(controller.Movie, window)
    {
        Window = window;
        var view = window.View;
        view.Show = controller.ShowClick;
        view.Detail = controller.DetailClick;
        view.Leave = controller.CloseClick;
        view.Join = controller.OnTimeClick;
        Join(view, () => { if (controller.Native == view) controller.Native = null; });
        window.Moved = Resize;
        controller.Native = view;
        controller.NativePlace = (w, h) => Put(window.On(w, h));
    }

    protected override void Built(AsMovieClip e)
    {
        base.Built(e);
        e.scaleX = e.scaleY = Window.Scale;
        var (x, y) = Window.Button;
        button = Box(e, "m_btnShow", MailNoteWindow.ButtonWide, MailNoteWindow.ButtonTall);
        (button.x, button.y) = (x, y);
        Put(Window.On(Player.StageW, Player.StageH));
    }

    /// <summary>On whole units: the movie's place ends between two at most sizes of the screen, and all lines of the note are soft there.</summary>
    void Put((double X, double Y) at) { if (Entity != null) (Entity.x, Entity.y) = (Whole(at.X), Whole(at.Y)); }

    internal static double Whole(double at) => Math.Floor(at + 0.5);

    protected override (double Width, double Height, double BarWidth, double BarHeight) Sizes => Window.View.Shows ? (Window.Note.Width, Window.Note.Height, 0, 0) : default;
    protected override (double X, double Y, double BarX, double BarY) Places => (Window.Note.X, Window.Note.Y, 0, 0);

    /// <summary>It comes by itself in the middle of the game: the pad stays where it is.</summary>
    protected override bool PadEntersByItself => false;

    protected override void ShowTooltip(in Place at)
    {
        if (at.Part == (int)MailNoteSpot.Item && Window.View.TipOf(Window.View.Item) is { } tip) Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
    }
}
