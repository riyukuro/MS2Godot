using Ms2.Formats.Options;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

/// <summary>The token pocket drawn by the engine (<see cref="NativeWindowHost"/>), over <see cref="TokenPocketController"/>.</summary>
public sealed partial class TokenPocketWindowHost : NativeWindowHost
{
    /// <summary>How long a currency's text stays (AddTokenSlot: offDelay).</summary>
    const int TextStays = 5000;

    public readonly TokenPocketWindow Window;
    readonly TokenPocketController controller;

    public TokenPocketWindowHost(TokenPocketController controller) : this(controller, new TokenPocketWindow()) { }

    TokenPocketWindowHost(TokenPocketController controller, TokenPocketWindow window)
        : base(controller.Movie, window, GuildWindowHost.StageWidth, GuildWindowHost.StageHeight)
    {
        (this.controller, Window) = (controller, window);
        window.Model.Opening = Build;
        window.Model.Resized = Resize;
        window.CloseAsked = () => Send("onCloseDialog");
        window.WindowDrag = StartWindowDrag;
        window.WindowDrop = StopWindowDrag;
        window.Hovered = OnHover;
        controller.Native = window.Model;
    }

    public override void Release()
    {
        if (controller.Native == Window.Model) controller.Native = null;
    }

    void OnHover(TokenPocketHit from, TokenPocketHit to)
    {
        if (!NextTooltip(from == to, 0)) return;
        if (Window.TooltipOf(to) is var (key, at, align)) TextTooltip(Localize(key), at.X, at.Y, at.W, at.H, align, TextStays);
    }

    protected override (double Width, double Height, double BarWidth, double BarHeight) Sizes =>
        (TokenPocketWindow.Width, Window.Height, TokenPocketWindow.Width, TokenPocketWindow.BarHeight);
    protected override bool BarAt(double x, double y) => Window.HitTest(x, y).Part == TokenPocketPart.Bar;

    protected override WindowLook? Finds(double x, double y) => Window.HitTest(x, y).Part switch
    {
        TokenPocketPart.None or TokenPocketPart.Panel or TokenPocketPart.Bar => new(FingerHit.None, FingerSpot.Plain),
        _ => new(FingerHit.Target, FingerSpot.Plain),
    };
}
