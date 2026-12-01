using System;
using Godot;
using Ms2.Ui;

namespace Ms2Godot.Net;

// PullObjectWeaponAction (action key 0xd, actionkeyobject.cpp:1809-1968): the object weapon cube in front of the own pc.
public partial class LiveSession
{
    // the poll's input, set by PollInteract (the pc's or the ridee's point and facing, the field's cubes)
    System.Numerics.Vector3 pullFrom;
    float pullRotZ;
    ICubeCells pullCubes;
    bool pullPolled;
    Func<bool> pullPoll;
    // m_spCube (the cell key of the picked cube, -1 for none) and m_spCube28 (the cube highlighted now)
    int pullKey = -1, pullHighlighted = -1;

    /// <summary>The interact poll's last pick was PullObjectWeaponAction (key 0xd).</summary>
    public bool PullPolled => pullPolled;

    /// <summary>The picked cube's cell key (m_spCube), -1 for none.</summary>
    public int PullKey => pullKey;

    /// <summary>SetEntityHighlight(entity, on, 1, false) on a map weapon cube (cell key, on): the field's draw of it.</summary>
    public Action<int, bool> WeaponHighlight;

    /// <summary>
    /// PullObjectWeaponAction::vfunc_1 (@0x14095a4b0, :1888-1912): the pick (<see cref="PullObjectWeapon.Find"/>); a pick keeps
    /// its cube highlighted, a new one swaps the highlight, no pick takes it away. 0 B per poll.
    /// </summary>
    bool PollPullWeapon()
    {
        pullKey = PullObjectWeapon.Find(HeldItem.Held, OwnCurStateIdNow, pullFrom, pullRotZ, pullCubes);
        if (pullKey < 0)
        {
            if (pullHighlighted >= 0) WeaponHighlight?.Invoke(pullHighlighted, false);
            pullHighlighted = -1;
            return false;
        }
        if (pullKey != pullHighlighted)
        {
            if (pullHighlighted >= 0) WeaponHighlight?.Invoke(pullHighlighted, false);
            WeaponHighlight?.Invoke(pullKey, true);
            pullHighlighted = pullKey;
        }
        return true;
    }

    void ClearPullWeapon()
    {
        pullPolled = false;
        pullKey = pullHighlighted = -1;
        pullCubes = null;
    }

    /// <summary>
    /// The action key on the polled pull (PullObjectWeaponAction::vfunc_2 @0x14095a730, :1919-1950): nothing while an item is held
    /// or in the states the pick refuses; nothing unless the cube's ObjectWeaponItemCode (0xe52a2848) is found or not empty
    /// (<see cref="ICubeCells.PullSends"/>; every weapon cube flat carries it); a rider first rides off (SendRequestRideMode1(0):
    /// a battle or object mount refuses it, and the pull is not sent); then RequestCube 0x11 with the picked cube's cell key. The
    /// server answers ResponseCube 0x11 (the pc holds the item, <see cref="OnResponseCube"/>) or an error, which the build notice
    /// shows.
    /// </summary>
    public void UseWeaponPull()
    {
        if (pullKey < 0 || HeldItem.Held) return;
        if (PullObjectWeapon.RefusedState(OwnCurStateIdNow)) return;
        if (pullCubes == null || !pullCubes.PullSends(pullKey)) return;
        bool riding = player != null && IsInstanceValid(player) && player.Mount != null;
        if (riding && !RideOffForLift()) return;
        GD.Print($"live: RequestCube pull weapon cell 0x{pullKey:x}");
        Send(new Ms2.Net.Packets.WeaponPullRequest(pullKey));
    }
}
