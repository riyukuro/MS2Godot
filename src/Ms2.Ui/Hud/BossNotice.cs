using Ms2.Net;
using Ms2.Quest;

namespace Ms2.Ui.Hud;

/// <summary>
/// The world share info's boss notice: CSceneStateGame::OnWorldShareInfo (@0x141733b30, scenestategame.cpp:9756-9784), mode 0
/// (SpecialNPCInfo). The notice passes only for an npc with bossNotify, on a public world map tile, in a visited field, while
/// the player is in a plain field, when the option check (<see cref="Check"/>) passes; then UIWorldShareInfoEventDispatcher
/// hands it to its one listener, UISidePopupTalk (<see cref="SidePopupTalkController.NotifyBoss"/>).
/// </summary>
public sealed class BossNotice
{
    /// <summary>FindNpcData(npc) and its m_bBossNotify.</summary>
    public Func<int, bool> BossNotify = _ => false;
    /// <summary>WorldMapManager::FindMapTileByKey(field) and the tile's m_21 (public).</summary>
    public Func<int, bool> TilePublic = _ => false;
    /// <summary>Unk_ArrayFind(DAT_143ab3058, field) != -1: the field is visited.</summary>
    public Func<int, bool> Visited = _ => false;
    /// <summary>FUN_140930b10 (unit_14092f420_accountsessionstate.cpp:779): the current field's type (DAT_143ab2878) is not 0.</summary>
    public Func<bool> SpecialField = () => false;
    /// <summary>CGameOption status m_n18: DisplayBossMonsterNotify (0 all, 1 quest targets, 2 none).</summary>
    public Func<int> DisplayOption = () => 0;
    /// <summary>CQuestManager FUN_1416cede0 (<see cref="QuestCommon.NpcTargetQuest"/>): the started quest that targets the npc, 0 none.</summary>
    public Func<int, int> TargetQuest = _ => 0;
    /// <summary>The local player's level (PCBase vfunc_78); null without a local player.</summary>
    public Func<int?> PlayerLevel = () => null;
    /// <summary>FindNpcData(npc)->GetLevel(); null without npc data.</summary>
    public Func<int, int?> NpcLevel = _ => null;
    /// <summary>Client::Constants BossNotifyAbsLevel (+0xcf88; Define default 5, unit_1402ab440_constantsblocks.cpp:1491).</summary>
    public int AbsLevel = 5;

    /// <summary>OnWorldShareInfo mode 0's checks in order; true with the option check's type and value when it passes.</summary>
    public bool Accept(int npc, int field, out int type, out int value) => Accept(npc, field, out type, out value, out _);

    /// <summary><see cref="Accept(int, int, out int, out int)"/> with the first check that refused the notice (null when it
    /// passes), for the live run's report.</summary>
    public bool Accept(int npc, int field, out int type, out int value, out string rejected)
    {
        type = 2;
        value = 0;
        rejected = !BossNotify(npc) ? "no bossNotify"
            : !TilePublic(field) ? "world map tile not public"
            : !Visited(field) ? "field not visited"
            : SpecialField() ? "player in a special field"
            : null;
        if (rejected != null) return false;
        int option = DisplayOption();
        if (Check(option, npc, TargetQuest, PlayerLevel(), NpcLevel(npc), AbsLevel, out type, out value)) return true;
        rejected = $"option {option} check";
        return false;
    }

    /// <summary>
    /// FUN_14125c5d0 (@0x14125c5d0, gameoptionstruct.cpp:1441-1485): type 2 value 0 to start. Option 1: only a quest target
    /// passes (type 1, the quest). Option 0: a quest target passes as type 1; else, with a local player and npc data, an npc
    /// of level 50 or more passes (type 0) for a player of level 50 or more, a lower npc when the levels differ by at most
    /// <paramref name="absLevel"/>. Option 2 (and any other) never.
    /// </summary>
    public static bool Check(int option, int npc, Func<int, int> targetQuest, int? playerLevel, int? npcLevel, int absLevel,
                             out int type, out int value)
    {
        type = 2;
        value = 0;
        if (option == 1)
        {
            value = targetQuest(npc);
            if (value == 0) return false;
            type = 1;
            return true;
        }
        if (option != 0) return false;
        value = targetQuest(npc);
        if (value != 0)
        {
            type = 1;
            return true;
        }
        if (playerLevel is not int player || npcLevel is not int level) return false;
        player = (ushort)player;
        if (level >= 50)
        {
            if (player < 50) return false;
        }
        else if (Math.Abs(player - level) > absLevel) return false;
        type = 0;
        return true;
    }
}

/// <summary>
/// UIWhisperNotifyDialog's system whisper (0x4e5e, AddSystemWhisper @0x141b52570, uiwhispernotifydialog.cpp:303-345): the
/// boss notice the side popup has no popup for. Nothing while the dialog is not loaded (FUN_1422dc2d0) or within 60 s of the
/// npc's last one (FUN_141b52a60, m_systemTimes); an npc without data shows nothing. The whisper is s_quest_boss_notify
/// (0x5eb) of the npc's display name, the chat line (FUN_1412751b0 kind 0x14) s_quest_boss_notify_chat (0x5ec) of the
/// notice's hour and minute (CMsTime, the server's zone) and the name; with type 1 and a known quest both get
/// s_quest_boss_notify_quest (0x5ed) of its title. ReplaceValueWords runs on both.
/// </summary>
public sealed class SystemWhisperNotice
{
    /// <summary>FUN_1422dc2d0: the dialog's movie is loaded (the game scene opens it with the HUD, uiservice.cpp:733).</summary>
    public Func<bool> Loaded = () => true;
    /// <summary>GetTickCountMs2, in ms.</summary>
    public Func<long> Ticks = () => Environment.TickCount64;
    /// <summary>FUN_1401aa6a0: the npc's title and name.</summary>
    public Func<int, string> NpcDisplayName = _ => "";
    /// <summary>FindNpcData(npc)->m_strPortrait; null without npc data.</summary>
    public Func<int, string> Portrait = _ => null;
    /// <summary>GetQuestTitle(quest, true); null without quest data.</summary>
    public Func<int, string> QuestTitle = _ => null;
    /// <summary>CReservedWordTable::ReplaceValueWords.</summary>
    public Func<string, string> ReplaceValueWords = s => s;
    /// <summary>The common string of an id (GetStringCommon).</summary>
    public Func<int, string> Common = _ => "";
    /// <summary>The movie's addSystemWhisper(id, portrait, text).</summary>
    public Action<string, string, string> AddSystemWhisper;
    /// <summary>FUN_1412751b0(text, 0x14): the chat log's system notice line.</summary>
    public Action<string> ChatLine;

    readonly Dictionary<int, long> systemTimes = new();     // m_systemTimes

    /// <summary>The last whisper and chat line, for checks.</summary>
    public string LastWhisper { get; private set; }
    public string LastLine { get; private set; }

    public void Add(int npc, long time, int type, int value)
    {
        if (!Loaded()) return;
        long now = Ticks();
        if (systemTimes.TryGetValue(npc, out long tick) && unchecked((uint)(now - tick)) <= 60000) return;
        string name = NpcDisplayName(npc) ?? "";
        string text = ReplaceValueWords(ClientFormat.Format(Common(0x5eb), name)) ?? "";
        string portrait = Portrait(npc);
        if (portrait == null) return;
        string extra = "";
        if (type == 1 && value != 0 && QuestTitle(value) is { } title) extra = ClientFormat.Format(Common(0x5ed), title);
        if (type == 1) text += extra;
        LastWhisper = text;
        AddSystemWhisper?.Invoke(npc.ToString(System.Globalization.CultureInfo.InvariantCulture), portrait, text);
        systemTimes[npc] = now;
        var t = MsTime.LocalTm(time);
        string log = ClientFormat.Format(Common(0x5ec), t.Hour, t.Minute, name);
        if (type == 1) log += extra;
        log = ReplaceValueWords(log) ?? "";
        LastLine = log;
        ChatLine?.Invoke(log);
    }
}
