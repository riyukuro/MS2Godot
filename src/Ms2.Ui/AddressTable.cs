using System;
using Ms2.Formats.World;
using Ms2.Net;
using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>
/// CAddressTable's text half (addresstable.cpp:192-236) and the callers that build a home's address with it. GetText
/// (@0x140979570) is CStringTable FUN_141811980(3, id), the map name table, so it is the caller's map name lookup. The group
/// check is FUN_1408a0d30 (@0x1408a0d30, ugcmapdata_1.cpp:221-229), <see cref="UgcMapTable.GroupOf"/>. The address rows
/// (GetAddress, the address xml) are not read by any of these.
/// </summary>
public static class AddressTable
{
    /// <summary>The separator FormatChecked and FormatBuddy put between the map name and the argument ("{0} \x2014 {1}").</summary>
    public const string Separator = " — ";

    /// <summary>GetTextChecked (@0x1409795f0, :199-206): the map's name when the map has the group, else "". The third
    /// argument is unused.</summary>
    public static string GetTextChecked(UgcMapTable maps, Func<int, string> mapName, int map, int group) =>
        maps?.GroupOf(map, group) == null ? "" : mapName?.Invoke(map) ?? "";

    /// <summary>FormatChecked (@0x1409796e0, :209-215): the argument alone when GetTextChecked is empty, else
    /// "{map name} — {argument}".</summary>
    public static string FormatChecked(UgcMapTable maps, Func<int, string> mapName, int map, int group, string arg) =>
        Join(GetTextChecked(maps, mapName, map, group), arg);

    /// <summary>FormatBuddy (@0x1409798a0, :229-236): as FormatChecked, but the map name is empty when the character's buddy
    /// entry (CBuddyManager::FindByAccount) is blocked (GetBuddyText @0x1409797c0, FUN_1401cc5b0).</summary>
    public static string FormatBuddy(BuddyInfo buddy, UgcMapTable maps, Func<int, string> mapName, int map, int group, string arg) =>
        Join(buddy is { Blocked: true } ? "" : GetTextChecked(maps, mapName, map, group), arg);

    static string Join(string name, string arg) => name.Length == 0 ? arg ?? "" : name + Separator + (arg ?? "");

    /// <summary>MyPC::FUN_141527ed0 (@0x141527ed0, mypc.cpp:2104-2113): the pc has the info, a home, and +0x20 or +0x24 set.</summary>
    public static bool HasPlot(OwnHome home) =>
        home?.Info is { } i && !home.HasNoHome && (i.Field20 != 0 || i.Field24 != 0);

    /// <summary>MyPC::GetHomeAddress (@0x1415281c0, mypc.cpp:2177-2187): with a home, FormatChecked(+0x20, +0x24, 0, +0x28),
    /// else "".</summary>
    public static string HomeAddress(OwnHome home, UgcMapTable maps, Func<int, string> mapName) =>
        home == null || home.HasNoHome || home.Info is not { } i ? "" : FormatChecked(maps, mapName, i.Field20, i.Field24, i.Field28);

    /// <summary>
    /// UIHomeInfoDialog::GetAddressText (@0x1412c7140, uihomeinfodialog.cpp:540-555): the cube map's name (s1c8); with a local
    /// player that has a plot (<see cref="HasPlot"/>) FormatChecked(f1b8, f1b4, f1b0, s1c8). f1b8 is the LoadUgcMap house info's
    /// fourth i32 (<see cref="CubeMapInfo.PlotNumber"/>, FUN_1410c3160(nE)) and f1b4 the third (<see cref="CubeMapInfo.PlotMapId"/>,
    /// FUN_1410c3120(nD)); the client reads f1b8 as the map and f1b4 as the group, as FUN_141902ac0 (uicommon.cpp:2069-2080) and
    /// the save slot dialog's FUN_1408a06a0(f1b8, f1b4) do.
    /// </summary>
    public static string HomeInfoAddress(bool hasPlayer, OwnHome home, CubeMapInfo cubeMap, UgcMapTable maps, Func<int, string> mapName)
    {
        string name = cubeMap?.Name ?? "";
        if (!hasPlayer || cubeMap == null || !HasPlot(home)) return name;
        return FormatChecked(maps, mapName, cubeMap.PlotNumber, cubeMap.PlotMapId, name);
    }

    /// <summary>
    /// CProxyGameObject::FUN_1416c2600 (@0x1416c2600, proxygameobject.cpp:317-344), the nearby tab's address: the local player's
    /// GetHomeAddress; for another character its buddy entry's home (FindByAccount) replaces the proxy's; a map above 0 gives
    /// FormatChecked when the map has the group, else ""; a map of 0 or less gives the home name.
    /// </summary>
    public static string ProxyAddress(bool self, string ownAddress, BuddyInfo buddy, int map, int group, string homeName,
        UgcMapTable maps, Func<int, string> mapName)
    {
        if (self) return ownAddress ?? "";
        if (buddy != null) { map = buddy.HomeMapId; homeName = buddy.HomeName; group = buddy.HomePlot; }
        if (map > 0) return maps?.GroupOf(map, group) != null ? FormatChecked(maps, mapName, map, group, homeName) : "";
        return homeName ?? "";
    }
}
