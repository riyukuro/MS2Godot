using Ms2.Avm2.Flash;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>Puts the phone's revival card in the movie's place, with the calls of <see cref="RevivalWindowHost"/>.</summary>
public sealed class PhoneRevivalHost : PhoneWindowHost
{
    public readonly PhoneRevivalWindow Window;
    readonly RevivalDialogController controller;

    public PhoneRevivalHost(RevivalDialogController controller, PhoneRevivalWindow window)
        : base(controller.Movie, window, ChatWindowHost.StageWidth, ChatWindowHost.StageHeight)
    {
        (this.controller, Window) = (controller, window);
        var state = window.State;
        state.Opening = Build;
        RevivalWindowHost.Connect(state, controller, (name, args) => Send(name, args));
        window.Translate = Localize;
        controller.Native = state;
    }

    protected override void Built(AsMovieClip e) => Window.Start();

    public override void Release()
    {
        if (controller.Native == Window.State) controller.Native = null;
        Window.Closed();
    }
}
