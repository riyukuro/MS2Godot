using Ms2.Ui.Skills;

namespace Ms2.Ui.Hud;

/// <summary>
/// What the Mushking skin window's avatar shows after OnItemSelect (the restore's maplesurvivalskindialog.cpp:250-288) picks a
/// row: the window's AvatarPC with its tail, its mount and its glide. The host draws it; this keeps the client's order:
/// <list type="bullet">
/// <item><see cref="StopTail"/>: FUN_141663ea0 on every pick that names a row, before the skin lookup: the tail's count 0 and
/// its links removed.</item>
/// <item><see cref="Tail"/> (category 0): UIAvatarPC::FUN_1418bd150 (uiavatarbase.cpp:1564): vfunc_20(0, 0, 0) puts the turned
/// object's root rotation back to none (vfunc_23: the mount while riding, else the avatar; the window's angles are kept, so
/// the next drag turns from them again), then AvatarPC::FUN_1409f4cf0 (avatarpc.cpp:603-608): the idle state (vfunc_59(1),
/// which ends a glide; while riding the mount takes it, pcbase.cpp:1098) and SetTailEffect(3, value1).</item>
/// <item><see cref="Ride"/> (category 1): AvatarPC::ShowRidee (avatarpc.cpp:562-599): nothing for an item that is not a
/// ride item; the same mount item again changes nothing; else the mount (a new one, or the one there reloaded with the new
/// item's row, AvatarRidee::vfunc_58) carries the avatar in the idle state at the avatar's place (a glide ends).</item>
/// <item><see cref="Glide"/> (category 2): AvatarPC::FUN_1409f42a0 (avatarpc.cpp:515-524): the glide state with the item's
/// glide row; while riding the mount takes the state (vfunc_59's redirect) and shows nothing new (INFERRED: a ridee has no
/// glide sequence).</item>
/// </list>
/// Nothing takes the avatar off a mount: the window's avatar rides until the window goes.
/// </summary>
public sealed class AvatarSkinPreview
{
    /// <summary>TailEffectDefaultID: the PC ctor's tail object row (pc.cpp:734-737); without it the PC has no tail object
    /// and SetTailEffect does nothing.</summary>
    public const int DefaultTail = 101;
    /// <summary>kTailPreviewCount: the links SetTailEffect asks for.</summary>
    public const int TailLinks = 3;

    /// <summary>The mount item ridden (0: none) and its riding row id.</summary>
    public int RideItem { get; private set; }
    public int RideId { get; private set; }
    public bool Riding => RideItem != 0;
    /// <summary>The glide row the avatar glides with; null when it does not glide.</summary>
    public GlideData Gliding { get; private set; }

    /// <summary>FUN_141663ea0: the tail stopped (the host clears its links).</summary>
    public void StopTail() { }

    /// <summary>FUN_1418bd150's idle state: a glide ends unless the mount takes the state.</summary>
    public void Tail()
    {
        if (!Riding) Gliding = null;
    }

    /// <summary>ShowRidee: true when the mount changes (the host makes the mount of <paramref name="rideId"/>).</summary>
    public bool Ride(int itemId, bool isRideItem, int rideId)
    {
        if (!isRideItem || itemId == 0) return false;
        if (Riding && RideItem == itemId) return false;
        RideItem = itemId;
        RideId = rideId;
        Gliding = null;
        return true;
    }

    /// <summary>FUN_1409f42a0: true when the avatar's own state changes (not while riding). A null row is the state's own
    /// refusal: the avatar stays in the idle (INFERRED: StateGlide with no row makes no glide).</summary>
    public bool Glide(GlideData row)
    {
        if (Riding) return false;
        Gliding = row;
        return true;
    }
}
