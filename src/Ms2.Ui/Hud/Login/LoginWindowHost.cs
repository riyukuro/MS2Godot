using Ms2.Avm2.Flash;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

/// <summary>The login form drawn by the engine, at the place and with the two lines of text that the movie's has: what reads
/// <c>m_inputID</c> and <c>m_inputPW</c> finds them.</summary>
public sealed class LoginWindowHost : PlacedWindowHost
{
    public readonly LoginWindow Window;
    double stageW, stageH;

    public LoginWindowHost(LoginDialogController controller) : this(controller, new LoginWindow(new LoginView())) { }

    LoginWindowHost(LoginDialogController controller, LoginWindow window) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        window.Posed = Pose;
        window.View.Placing = (w, h) => { (stageW, stageH) = (w, h); Pose(); };
        controller.Native = window.View;
    }

    protected override void Built(AsMovieClip e)
    {
        base.Built(e);
        var id = Line(e, "m_inputID", LoginView.IdLength, LoginWindow.IdY, LoginWindow.IdWide);
        var password = Line(e, "m_inputPW", LoginView.PasswordLength, LoginWindow.PasswordY, LoginWindow.PasswordWide);
        // masked, which the original never does (LoginDialogController.OnLoadComplete); no input method and no copy either
        password.Field.displayAsPassword = true;
        Window.Take(id, password);
        (stageW, stageH) = (Player.StageW, Player.StageH);
        Pose();
    }

    NativeTextField Line(AsMovieClip e, string name, int most, double y, double width)
    {
        var line = new NativeTextField(Player, e, name, most);
        line.Place(LoginWindow.LineX, y, width, LoginWindow.LineHigh);
        return line;
    }

    /// <summary>Where the panel stands at rest: in the middle, 14 units over the lower edge of a stage 1080 high, as the movie's
    /// alignment() puts it at every size.</summary>
    public static (double X, double Y) RestOf(double stageW, double stageH) => (stageW / 2 - 213.9, Math.Round(stageH - 176 - 39 * Math.Min(1, stageH / 1080)) - 19);

    /// <summary>The point of the panel its growing leaves where it is (login_dialog's frames 1-8).</summary>
    const double PivotX = 217.5, PivotY = 95;

    void Pose()
    {
        if (Entity == null) return;
        var (view, rest) = (Window.View, RestOf(stageW, stageH));
        Entity.x = rest.X + (1 - view.Scale) * PivotX;
        Entity.y = rest.Y + (1 - view.Scale) * PivotY;
        Entity.scaleX = Entity.scaleY = view.Scale;
        Entity.alpha = view.Alpha;
    }

    /// <summary>Nothing of a form that goes or is gone can be pressed.</summary>
    protected override WindowLook? Finds(double x, double y) => Window.View.Usable ? base.Finds(x, y) : null;
}
