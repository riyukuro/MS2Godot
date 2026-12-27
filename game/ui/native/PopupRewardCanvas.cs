using System;
using System.Collections.Generic;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The weekly reward's detail window (uidungeonpopuprewarddialog): the counts on the left, the gauge with its steps and their
/// items, and the button that starts the week's count again. A version's picture says where the parts are and whether it has the block
/// with the counts.</summary>
public sealed partial class PopupRewardCanvas : RewardPanelCanvas
{
    public const string Movie = "uidungeonpopuprewarddialog";
    const string Dialog = "UIDungeonPopupRewardDialog";
    static readonly StringName NodeName = "PopupRewardCanvas";
    readonly PopupRewardWindow win;
    readonly PopupRewardWindowHost host;
    public PopupRewardWindow Window => win;

    public PopupRewardCanvas(PopupRewardWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, Dialog, (int)PopupRewardPart.Slot, host, host.Window, assets, art, image, missing)
    {
        (this.host, win) = (host, host.Window);
        Name = NodeName;
    }

    public static void Ask(NativePictures p)
    {
        Rests(p, Exit);
        Own(p, Dialog);
        AskPanel(p, Dialog);
    }

    /// <summary>The window's top left corner in the dialog's own places: the title bar's.</summary>
    static Vector2 Corner(NativePictures p) => p.BoundsOf(Dialog, "m_dragBar")?.Position ?? Vector2.Zero;

    /// <summary>The places the running version's picture has.</summary>
    public static PopupRewardPlaces PlacesOf(NativePictures p)
    {
        var bar = p.BoundsOf(Dialog, "m_dragBar") ?? default;
        return PanelOf(p, Dialog, Corner(p), bar.Size.X, 218, bar.Size.Y);
    }

    protected override PopupRewardPlaces PanelAt => win.At;
    protected override bool Members(string binding, List<(string Name, object Value)> members) => host.Members(binding, members);
    protected override bool HasLight => false;

    protected override Face? FaceOf(in Place p) => (PopupRewardPart)p.Part switch
    {
        PopupRewardPart.Close => new(Exit),
        PopupRewardPart.Info => new(InfoButton),
        PopupRewardPart.Reset => new(ResetButton, "$s_dungeon_popup_reward_reset") { Grows = true },
        _ => null,
    };

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        Ground(back, Dialog, -Corner(pics));
        DrawPanel(win.Model, back, front);
    }
}
