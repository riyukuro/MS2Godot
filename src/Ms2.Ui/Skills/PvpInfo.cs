namespace Ms2.Ui.Skills;

/// <summary>
/// A PC's CPvPInfo (commonfiles/pvpinfo.cpp): the point, team and mode CPvPInfo::ReadPointTeamMode reads (pvpinfo.cpp:156,
/// from FieldAddUser and Pvp 'd'); the ctor zeroes them.
/// </summary>
public readonly record struct PvpInfo(int Point, byte Team, byte Mode)
{
    /// <summary>CPvPInfo::HasPoint @0x140743550: 0 &lt; m_nPoint (PC::HasPvPPoint).</summary>
    public bool HasPoint => 0 < Point;
    /// <summary>CPvPInfo::IsMode1 @0x140743590 (commonfiles/pvpinfo.cpp:48).</summary>
    public bool IsMode1 => Mode == 1;
    /// <summary>CPvPInfo::IsMode2 @0x1407435d0 (commonfiles/pvpinfo.cpp:54).</summary>
    public bool IsMode2 => Mode == 2;
    /// <summary>CPvPInfo::IsMode3 @0x140743610 (commonfiles/pvpinfo.cpp:60).</summary>
    public bool IsMode3 => Mode == 3;
    /// <summary>CPvPInfo::IsMode4 @0x140743650 (commonfiles/pvpinfo.cpp:66).</summary>
    public bool IsMode4 => Mode == 4;
    /// <summary>CPvPInfo::IsOnePunchMode @0x1407436d0 (commonfiles/pvpinfo.cpp:78).</summary>
    public bool IsOnePunchMode => Mode == 5;
    /// <summary>CPvPInfo::IsMode10 @0x140743690 (commonfiles/pvpinfo.cpp:72).</summary>
    public bool IsMode10 => Mode == 10;

    /// <summary>
    /// PC::vfunc_116 (pc.cpp:4490), the PC's team for the hit filter and the interaction kind: the point when it has one, else 1.
    /// STILL-OPEN: the hide-and-seek sides (0xc9 / 0xca) and the water gun battle team (feature 0x10e) come before the 1; neither
    /// event is ported, so no PC has them.
    /// </summary>
    public int PcTeam => HasPoint ? Point : 1;
}
