using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>
/// UIAvatarPet in a pet window's render target: the info page's preview (PetInfoPreview, tabcontentspetinfo.cpp:997-1110),
/// the collect page's (TabContentsPetCollect, tabcontentspetcollect.cpp:457-575) and the other player's pet window.
/// <list type="bullet">
/// <item>Model (AvatarPet::vfunc_62 @0x1409f8760, avatarpc.cpp:1150): the kfm of the npc whose id is the pet row's code
/// (FindNpcData(kPet-&gt;GetId()), <see cref="PetData.Id"/>) at the npc's model scale, at the origin (CreateAvatarPet
/// @0x1409f8510), playing Idle_A (AvatarPet::vfunc_12 @0x1409f8c00).</item>
/// <item>Camera (PetInfoPreview::vfunc_7 @0x140cbc010, TabContentsPetCollect::vfunc_7 @0x140cae970): ApplyRideeCamera's
/// target (UgcshopRideeCameraLookat) and eye (UgcshopRideeCameraPos added to the target), 5 zoom steps between 500 (the
/// farthest) and 100 (the closest) at UgcshopRideeCameraZoomVelocity; the angle FUN_141b48480(0xb, 0), the preview angle
/// of kind 11 (<see cref="StartAngle"/>).</item>
/// <item>Turning and zoom: the window's OnAvatar* calls go to the avatar's vfunc_27 (<see cref="AvatarControl"/>).</item>
/// </list>
/// The window makes the avatar, then loads its render target ("loadRenderTarget", vfunc_o178_1, at once: the model is built
/// when the target is drawn); dropping it unloads the target.
/// </summary>
public sealed class PetPreviewAvatar
{
    /// <summary>FUN_141b48480(0xb, 0): <see cref="RideeAvatar.PreviewAngle"/> of kind 11.</summary>
    public static readonly float StartAngle = RideeAvatar.PreviewAngle(11);
    /// <summary>The camera data's n28: the zoom steps.</summary>
    public const int ZoomSteps = 5;
    /// <summary>f1c: m_fMinDistance, the farthest the camera zooms out.</summary>
    public const float MinDistance = 500f;
    /// <summary>f20: m_fMaxDistance, the closest the camera zooms in.</summary>
    public const float MaxDistance = 100f;

    /// <summary>The pet row whose npc is drawn.</summary>
    public PetData Row { get; private set; }

    /// <summary>The avatar's turning (no rotate limit, the start angle about z).</summary>
    public AvatarControl Control { get; } = new(new AvatarRotateLimit(0f, 360f), 0f, 0f, StartAngle);

    /// <summary>Raised when <see cref="SetPet"/> changes the row: the view builds the new model.</summary>
    public event Action Changed;

    public PetPreviewAvatar(PetData row) => Row = row;

    /// <summary>UIAvatarPet::SetItemData on the avatar the page keeps: the new pet's model, then vfunc_o178_0
    /// (@0x140caec50) turns it back to <see cref="StartAngle"/>.</summary>
    public void SetPet(PetData row)
    {
        if (ReferenceEquals(row, Row)) return;
        Row = row;
        Control.ResetAngle();
        Changed?.Invoke();
    }

    /// <summary>vfunc_27 of the avatar: the OnAvatar* mouse calls.</summary>
    public bool OnCallback(string name, IReadOnlyList<object> args) => Control.OnCallback(name, args);
}
