using System.Collections.Generic;

namespace Ms2.Formats.Text;

/// <summary>
/// MakePvpStringMap (@0x14084cb30, stringidinterfacebase.cpp:34-100) and StringManager category 3
/// (stringidinterfacebase.cpp:221-223: StringXmlProc&lt;PVPStringId&gt; reading stringPVP.xml with key "id", value "name").
/// </summary>
public static class PvpStringIds
{
    /// <summary>The PvP string table file stem (string/&lt;lang&gt;/stringpvp.xml).</summary>
    public const string StringFile = "stringpvp";

    /// <summary>Key names ordered by PVPStringId (0..30, MakePvpStringMap @0x14084cb30).</summary>
    static readonly string[] Keys =
    {
        /* 0 */ "s_empty_string_PVP",
        /* 1 */ "s_dualwin1",
        /* 2 */ "s_dualwin2",
        /* 3 */ "s_dualwin3",
        /* 4 */ "s_dualwin4",
        /* 5 */ "s_dualwin5",
        /* 6 */ "s_dualwin6",
        /* 7 */ "s_dualwin7",
        /* 8 */ "s_dualwin8",
        /* 9 */ "s_dualwin9",
        /* 10 */ "s_dualprepareplayer",
        /* 11 */ "s_dualstartcombat",
        /* 12 */ "s_dualwinnermessage",
        /* 13 */ "s_duallosermessage",
        /* 14 */ "s_freeforallwin",
        /* 15 */ "s_onepunchwin",
        /* 16 */ "s_guilddualprepare",
        /* 17 */ "s_guilddualstartcombat",
        /* 18 */ "s_guildteamnotifycombat",
        /* 19 */ "s_guildteamnotifylastcombat",
        /* 20 */ "s_guildteamnotifygamestart",
        /* 21 */ "s_guildteamnotifygamestartdetail1",
        /* 22 */ "s_guildteamnotifygamestartdetail2",
        /* 23 */ "s_guildteamnotifygamestartdetail3",
        /* 24 */ "s_guildteamnotifyprepareplayer",
        /* 25 */ "s_guildteamnotifypreparearena",
        /* 26 */ "s_guildteamstartcombat",
        /* 27 */ "s_teamnotifygamedetail1",
        /* 28 */ "s_teamnotifygamedetail2",
        /* 29 */ "s_teamnotifygamedetail3",
        /* 30 */ "s_teamprepare",
    };

    public static int Count => Keys.Length;

    /// <summary>Returns the stringPVP.xml key for <paramref name="id"/>, or null when out of range.</summary>
    public static string Key(int id) => (uint)id < (uint)Keys.Length ? Keys[id] : null;

    /// <summary>Builds the id -> localized text dictionary from stringpvp.xml (key "id", value "name").</summary>
    public static Dictionary<int, string> Texts(IReadOnlyDictionary<string, string> raw)
    {
        var map = new Dictionary<int, string>(Keys.Length);
        if (raw == null) return map;
        for (int i = 0; i < Keys.Length; i++)
            if (raw.TryGetValue(Keys[i], out var text))
                map[i] = text;
        return map;
    }
}
