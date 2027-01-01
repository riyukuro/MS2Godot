using Ms2.Ui.Hud;
using Ms2.Ui.Pad;

namespace Ms2.Ui.ServerWindows;

/// <summary>Holds <see cref="ServerWindow"/> for its controller.</summary>
public sealed class ServerWindowHost : PlacedWindowHost
{
    public readonly ServerWindow Window;

    public ServerWindowHost(ServerWindowDialogController controller) : this(controller, new ServerWindow(new ServerWindowView())) { }
    ServerWindowHost(ServerWindowDialogController controller, ServerWindow window) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        controller.Native = window.View;
        window.SignAsked = () => { if (window.PlaceOf(new((int) ServerSpot.From, 0)) is { } at) Sign(at, 0); };
    }

    protected override bool Fits => true;

    protected override void PadPress(in PadPart place, PadMenu menu)
    {
        Window.View.Begins();
        base.PadPress(place, menu);
    }

    protected override void ShowTooltip(in Place at)
    {
        var view = Window.View;
        switch ((ServerSpot) at.Part)
        {
            case ServerSpot.From: Sign(at); break;
            case ServerSpot.Tab when !Window.Column.Layout.Fits(view.TabTitle(at.Index), ServerInk.Button, at.Width - ServerWindow.LinePad): Text(at, view.TabTitle(at.Index)); break;
            case ServerSpot.Foot: Button(at, WindowDescription.FootName, "", Window.Foot[at.Index]); break;
            case ServerSpot.Item when Window.PieceOf(at.Hit) is { Piece.Item: { } item } && view.TipOf(view.SlotOf(item)) is { } tip: Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height); break;
            case ServerSpot.Button when Window.PieceOf(at.Hit) is var (block, piece, _): Button(at, block.Part, block.Row, piece); break;
            case ServerSpot.Field or ServerSpot.Cut when Window.PieceOf(at.Hit) is { Piece: var piece } && !Window.Column.Layout.Fits(piece): Text(at, piece.Text); break;
        }
    }

    // a button that is off says why; one whose text is cut says it whole
    void Button(in Place at, string part, string row, ServerPiece piece)
    {
        string text = Window.Column.Layout.Fits(piece) ? null : piece.Text, why = Window.View.WhyOff(part, row, piece.Button);
        if (text != null || why != null) Text(at, text != null && why != null ? text + "\n" + why : text ?? why);
    }

    /// <summary>How the tooltip movie is asked to place the sign's words: above it and centred, because the hand of the mouse hangs below it and
    /// would cover the first words. Below it where the sign is so near the top of the screen (<paramref name="top"/>) that they would lie over it.</summary>
    internal static int SignAlign(double top) => top < TwoLines ? 2 : 1;
    const double TwoLines = 70;

    void Sign(in Place at, int wait = 300)
        => TextTooltip(Window.View.SignWords, at.X, at.Y, at.Width, at.Height, SignAlign(Entity.LocalToGlobal(at.X, at.Y).Item2), onDelay: wait);
    void Text(in Place at, string text) => TextTooltip(text, at.X, at.Y, at.Width, at.Height, 0);
}
