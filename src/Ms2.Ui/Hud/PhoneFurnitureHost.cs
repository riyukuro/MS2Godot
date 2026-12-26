using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The phone's furnishing palette on the stage of the dialogs. Its player holds the search field, which keeps the runtime's editing and
/// input method. The controller's calls of the movie's lists end here (<see cref="INativeCubePalette"/>), and the window's taps come back to it.
/// </summary>
public sealed class PhoneFurnitureHost : PhoneWindowHost, INativeCubePalette
{
    public readonly PhoneFurnitureWindow Window;
    public AsTextField Search { get; private set; }
    readonly UgcCubePaletteDialogController controller;

    public PhoneFurnitureHost(UgcCubePaletteDialogController controller, PhoneFurnitureWindow window, double stageWidth, double stageHeight)
        : base(controller.Movie, window, stageWidth, stageHeight)
    {
        (this.controller, Window) = (controller, window);
        window.Translate = Localize;
        window.FocusSearch = Focus;
        window.WriteSearch = text => { if (Search != null && Search.text != text) { Search.text = text; Search.setSelection(text.Length, text.Length); } };
        controller.Native = this;
        controller.BackInside = window.StepsBack;
        controller.TypePlace = type => window.TypeAt(type) is { } at ? ((at.X - left) / scale, (at.Y - top) / scale) : null;
    }

    double left, top, scale = 1;

    AsObject INativeCubePalette.Open(UiHost host) => Build(host);
    void INativeCubePalette.ControlsChanged() => Window.ControlsChanged();
    void INativeCubePalette.ListChanged(bool show) => Window.ListChanged(show);
    void INativeCubePalette.RowSelected() => Window.RowSelected();
    void INativeCubePalette.PreviewChanged() => Window.PreviewChanged();
    void INativeCubePalette.RecentChanged() => Window.RecentChanged();
    int INativeCubePalette.FirstRow => Window.FirstRow;
    string INativeCubePalette.SearchText => Search?.text ?? Window.SearchText;
    bool INativeCubePalette.SearchFocused
    {
        get => Window.Searching;
        set { if (value) Window.OpenList(true); Focus(value); }
    }

    /// <summary>A tap on the strip brings nothing in front of a window that lies over it.</summary>
    protected override bool RaisedByPress => Window.Open;

    void Focus(bool on)
    {
        if (Search == null) return;
        if (on) Search.visible = true;
        Player.SetFocus(on ? Search : null, null);
    }

    protected override void Built(AsMovieClip e)
    {
        var f = Search = TextInput(e, "searchText", Window.SearchTextSize, 50);
        f.visible = false;
        Listen(f, "change", _ => Window.SearchTyped(f.text));
        Listen(f, "focusIn", _ => Window.SearchFocusChanged(true));
        Listen(f, "focusOut", _ => { f.visible = false; Window.SearchFocusChanged(false); });
        // the housing guide's arrow asks where the search field is: closed the list's button stands for it
        guided = Make<AsSprite>("flash.display.Sprite");
        (guided.name, guided.visible) = ("m_cubeSearch", false);
        e.addChild(guided);
        Window.StripBuilt = PlaceGuided;
        Window.Start();
    }

    protected override void Placed(double x, double y, double scale)
    {
        (left, top, this.scale) = (x, y, scale > 0 ? scale : 1);
        if (Search != null) PlaceField(Search, Window.SearchTextBox, Window.SearchTextSize);
        PlaceGuided();
    }

    AsSprite guided;
    void PlaceGuided()
    {
        if (guided == null) return;
        var at = Window.Strip.Hidden ? null : Window.Strip.Find("list");
        guided.visible = at != null;
        if (at != null) (guided.x, guided.y) = ((at.Box.X + at.Box.W / 2.0 - left) / scale, (at.Box.Y - top) / scale);
    }

    public override void Release()
    {
        if (controller.Native == this) (controller.Native, controller.BackInside, controller.TypePlace) = (null, null, null);
        Window.Closed();
    }
}
