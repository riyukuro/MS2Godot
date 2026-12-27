using Ms2.Avm2.Flash;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The stage side of <see cref="PhoneLoginWindow"/>: its two lines, under the movie's names.</summary>
public sealed class PhoneLoginHost : PhoneWindowHost
{
    public readonly PhoneLoginWindow Window;
    readonly LoginDialogController controller;
    PhoneTextLine id, password;

    public PhoneLoginHost(LoginDialogController controller, PhoneLoginWindow window)
        : base(controller.Movie, window, StoreWindowHost.StageWidth, StoreWindowHost.StageHeight)
    {
        (this.controller, Window) = (controller, window);
        window.View.Opening = Build;
        window.View.Report = Send;
        window.Translate = Localize;
        window.Moved = PlaceAgain;
        window.Posed = () => { if (Entity != null) Entity.alpha = window.View.Alpha; };
        controller.Native = window.View;
    }

    protected override void Built(AsMovieClip e)
    {
        id = WrittenLine(e, "m_inputID", Window.LineSize, LoginView.IdLength);
        password = WrittenLine(e, "m_inputPW", Window.LineSize, LoginView.PasswordLength);
        password.Field.displayAsPassword = true;
        Window.View.Take(id, password);
        Window.Start();
    }

    protected override void Placed(double x, double y, double scale)
    {
        if (id == null || password == null) return;
        PlaceField(id.Field, Window.IdBox, Window.LineSize);
        PlaceField(password.Field, Window.PasswordBox, Window.LineSize);
    }

    public override void Release()
    {
        if (controller.Native == Window.View) controller.Native = null;
        Window.Closed();
    }
}
