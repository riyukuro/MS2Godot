using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>What the pet uses by itself drawn natively: the picture of <see cref="PetUseWindow"/>.</summary>
public sealed partial class PetUseCanvas : PlacedCanvas
{
    public const string Movie = "uiitemautouseoptiondialog";
    const string Dialog = "uiitemautouseoptiondialog_dialog";
    static readonly StringName NodeName = "PetUseCanvas";
    static readonly string[] captions = ["m_textFieldItem1", "m_textFieldItem2"];

    readonly PetUseWindow win;
    readonly PetUseView view;

    public PetUseCanvas(PetUseWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        (win, view) = (host.Window, host.Window.View);
        Name = NodeName;
    }

    /// <summary>The panel, the darker field in it and the texts.</summary>
    static NativePicture Panel(NativePictures p) => p.Part(Dialog, "panel", static (n, _) => string.IsNullOrEmpty(n) || n == TextField || Array.IndexOf(captions, n) >= 0, 0, Transform2D.Identity);

    protected override bool HasLight => false;

    public static void Ask(NativePictures p)
    {
        AskPlain(p, null, 0);
        Panel(p);
        AskSlots(p); Rests(p, SlotOver);
        Rests(p, ButtonA);
        AskStretched(p, DropDown, PetUseWindow.WhenWide / DropDownWide);
        AskStretched(p, ListRow, PetUseWindow.RowWide / ListRowWide);
        p.Get(ListGround, 0, Scaled(PetUseWindow.WhenWide / ListGroundSize, PetUseWindow.ListHigh / ListGroundSize));
    }

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        var panel = Panel(pics);
        DrawPicture(back, panel, Vector2.Zero);
        DrawText(back, Named(panel, TextField), assets.Str(PetUseView.TitleLabel), Vector2.Zero);
        for (int i = 0; i < PetUseView.Rows; i++)
        {
            DrawText(back, Named(panel, captions[i]), view.Caption, Vector2.Zero);
            GroundSlot(At(PetUseWindow.SlotX, PetUseWindow.SlotY + i * PetUseWindow.Step), PetUseWindow.SlotSize, view, view.Item(i));
        }
    }

    protected override void DrawBox(DrawLayer back, DrawLayer front) => DrawChoices(back, PetUseWindow.WhenX, win.ListY(win.Open), PetUseWindow.WhenWide, PetUseWindow.ListHigh);

    protected override Face? FaceOf(in Place p) => (PetUseSpot)p.Part switch
    {
        PetUseSpot.Slot => new(SlotOver),
        PetUseSpot.When => new(DropDown, view.WhenLabels.ElementAtOrDefault(view.Picked(p.Index))) { Wide = DropDownWide, Selected = win.Open == p.Index },
        PetUseSpot.WhenRow => Choice(p, view.WhenLabels.ElementAtOrDefault(p.Index), win.Open >= 0 && p.Index == view.Picked(win.Open)),
        PetUseSpot.Accept => new(ButtonA, LootOptionView.OkLabel),
        PetUseSpot.Cancel => new(ButtonA, LootOptionView.CancelLabel),
        _ => null,
    };
}
