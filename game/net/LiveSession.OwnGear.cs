using System.Collections.Generic;
using Ms2.Net.Packets;

namespace Ms2Godot.Net;

/// <summary>
/// The own player puts something on whose model is not here: workers read it (<see cref="EquipApplier.PrepareChange"/>) and the body, with
/// its portrait, changes when they are done, a few frames later, as the other players' do (RemoteLayer.GearChange). The worn lists and
/// the windows change at once.
/// </summary>
public sealed partial class LiveSession
{
    EquipApplier.GearPrep ownGearPrep;
    EquipApplier ownGearDresser;
    readonly List<EquipSlot> ownGearForced = new();
    /// <summary>Own gear changes held for their models (for logs and checks).</summary>
    public static int OwnGearHeld;

    /// <summary>The own body's change waits for workers to read its models; false when they are here (or nothing may wait).</summary>
    bool HoldOwnGear(EquipSlot? force)
    {
        if (RemoteLayer.GearPrepOff || player == null || !IsInstanceValid(player)) return false;
        var dresser = Look.PlayerLook.ApplierOf(player.Visual);
        bool held = ownGearPrep != null;
        var prep = OwnLook() == null ? null : dresser?.PrepareChange(player.Visual, OwnWornWithGear(), OwnHeld(), EquipApplier.InBattleStance(player.Visual), first: true);
        if (held)
        {
            ownGearDresser.Drop(ownGearPrep);   // after the new one listed what both need
            if (dresser == ownGearDresser) prep?.WaitsSince(ownGearPrep);
        }
        (ownGearPrep, ownGearDresser) = (prep, dresser);
        if (prep == null && !held) return false;
        if (force is { } slot && !ownGearForced.Contains(slot)) ownGearForced.Add(slot);
        if (prep != null && (RemoteLayer.GearPrepPaused || !dresser.Advance(prep, false))) { if (!held) OwnGearHeld++; return true; }
        DressOwnGear();
        return true;
    }

    // each frame while one is held
    void TakeOwnGear()
    {
        if (player != null && IsInstanceValid(player) && Look.PlayerLook.ApplierOf(player.Visual) == ownGearDresser
            && (RemoteLayer.GearPrepPaused || !ownGearDresser.Advance(ownGearPrep, false)) && ownGearPrep.Ms < RemoteLayer.GearHoldMs) return;
        DressOwnGear();
    }

    /// <summary>The body is dropped: the next one is built in the items worn then.</summary>
    void DropOwnGear()
    {
        if (ownGearPrep != null) ownGearDresser.Drop(ownGearPrep);
        (ownGearPrep, ownGearDresser) = (null, null);
        ownGearForced.Clear();
    }

    /// <summary>An own cast begins: it is made with the gear the player has, its weapon's nodes and effects among it, so a change still
    /// being read is worn now (another player's cast waits for it: <see cref="RemoteLayer"/>'s GearWaits; the own one was sent).</summary>
    public void WearForCast() { if (ownGearPrep != null) DressOwnGear(); }

    void DressOwnGear()
    {
        var (prep, dresser) = (ownGearPrep, ownGearDresser);
        (ownGearPrep, ownGearDresser) = (null, null);
        // a new body (another field) was built in these items already
        if (prep != null && (player == null || !IsInstanceValid(player) || Look.PlayerLook.ApplierOf(player.Visual) != dresser))
        {
            dresser.Drop(prep);
            prep = null;
        }
        if (prep != null) dresser.Take(prep);
        try
        {
            OwnLookChanged?.Invoke();
            RedressBody(ownGearForced.Count > 0 ? ownGearForced[0] : null);
            for (int i = 1; i < ownGearForced.Count; i++) RedressBody(ownGearForced[i]);
        }
        finally
        {
            ownGearForced.Clear();
            if (prep != null) dresser.Release(prep);
        }
    }
}
