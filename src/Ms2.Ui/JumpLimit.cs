namespace Ms2.Ui;

/// <summary>
/// The house's jump restriction (cube map permission kind 0) on the own jump key (action 0x493e1).
/// - Unk_PCMove::WasKeyReleased, IsActionKeyReleased and FUN_1416840c0 (unit_141682f80.cpp:288, :304, :541) give no jump while
///   WorldService::FUN_141bdb5e0 (@0x141bdb5e0, worldservice_1.cpp:8951-8960) holds; its first test is FUN_141bdb660(0), the
///   permission (CubeMapInformationService::FUN_1410c3cd0(0)). Its other tests (no field, the field's HasLimitMove(1)) are
///   not read here.
/// - UIMainPlayerInfo::vfunc_13 (@0x1419ef930, uimainplayerinfo.cpp:645-660), every frame: unless the craft holds a lift
///   (PC::FUN_141659690) or the pc builds (IsCubeMode1), a jump key press under the permission shows
///   ShowSystemNotice(BlockFormat(0x60), 1, 1) and plays s_strNotThisPlace.
/// </summary>
public sealed class JumpLimit
{
    /// <summary>The notice's string common id (BlockFormat(0x60)).</summary>
    public const int NoticeId = 0x60;

    /// <summary>WorldService::FUN_141bdb660(0): the permission holds for the own pc.</summary>
    public Func<bool> Applies = () => false;

    /// <summary>The own pc's <see cref="Applies"/>: the field's cube map permission 0 (CubeMapInfo.PermissionApplies with a
    /// local pc) for the own account, a party member's account counted by <paramref name="party"/>. Read every physics tick
    /// the jump key is held, so the party test's delegate is made once here, not per call: 0 B per call.</summary>
    public static Func<bool> HousePermission(Func<Ms2.Net.CubeMapInfo> map, Func<long> ownAccount, Ms2.Net.Packets.PartyBook party)
    {
        Func<long, bool> member = party.IsMemberByAccountId;
        return () => map().PermissionApplies(0, ownAccount(), true, member);
    }
    /// <summary>The notice and its sound.</summary>
    public Action Refused;

    bool prevHeld;

    /// <summary>The jump the click walk asks for (a cube ahead, <c>MouseJumpRequest</c>): FUN_140ad2830 (mousecontroller.cpp:586)
    /// returns before it reaches the state while the house jump restriction holds, so the request is dropped, with no notice
    /// (the notice is the jump key's, <see cref="Filter"/>).</summary>
    public bool Mouse(bool request) => request && !Applies();

    /// <summary>The jump the move states get for a held jump key this frame.</summary>
    public bool Filter(bool held, bool holdsLift, bool cubeMode1)
    {
        bool pressed = held && !prevHeld;
        prevHeld = held;
        if (!held || !Applies()) return held;
        if (pressed && !holdsLift && !cubeMode1) Refused?.Invoke();
        return false;
    }
}
