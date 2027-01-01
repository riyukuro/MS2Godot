using Ms2.Net.Packets;
using Ms2.Ui.Skills;

namespace Ms2.Ui.Hud;

/// <summary>
/// What the Pvp packet's arena, ranking and guild battle modes do to the dialogs, notices and boxes after
/// <see cref="PvpManager"/> and <see cref="PvpRankingList"/> took their values: CSceneStateGame::OnPvp's modes 4, 9, 10, 11, 12 and
/// 0x11 (@0x141732350, scenestategame.cpp:4986-5070) and Unk_PvpTimer::OnMessage's 0x67, 0x68 and 0x6a
/// (unit_141017950_pvprankinglist.cpp:143-200). The host gives the dialogs: the open one or null (Unk_SSGGetDialog,
/// FUN_1410189e0, FUN_141018a80), or with <c>open</c> set the dialog opened first when it is closed (IsDialogClosed, OpenDialog).
/// </summary>
public sealed class PvpFieldDialogs
{
    public PvpFieldDialogs(PvpManager pvp) => Pvp = pvp;

    public PvpManager Pvp { get; }

    /// <summary>The global protocol: its 0x67 leaves the own PvP info alone (pvprankinglist.cpp:184-186 keeps FUN_1413440a0 out of
    /// the global build), so an open result dialog keeps the defaults of the free for all mode.</summary>
    public bool Gms2 { get; set; }

    /// <summary>The common strings: mode 9's and mode 10's chat lines, mode 11's box and its countdown line, mode 4's box.</summary>
    public const int RegisteredLine = 0x42b, CancelledLine = 0x42c, MatchedBox = 0x42d, MatchedCountdown = 0x2b8, TargetGuildBox = 0x3c8;
    /// <summary>The chat line kind of modes 9 and 10 (FUN_1412751b0(text, 0x14)).</summary>
    public const int LineKind = TalkKind.SystemNotice;
    /// <summary>Mode 11's box: SetTimer(0x19, 1, common 0x2b8).</summary>
    public const int MatchedSeconds = 0x19;
    /// <summary>DAT_143ae7a00 (scenestategame.cpp:1211): mode 9's sound.</summary>
    public const string RegisteredSound = "guildBattle_Apply";
    /// <summary>Mode 0x11's box of a zero result (GetStringCommonByKey).</summary>
    public const string ArenaFieldErrorKey = "s_rank_duel_ui_error_in_arena_field";

    /// <summary>GetStringCommon(id) and GetStringCommonByKey(key).</summary>
    public Func<int, string> Common = _ => "";
    public Func<string, string> CommonByKey = _ => "";
    /// <summary>FUN_1412751b0(text, kind): a chat log line.</summary>
    public Action<string, int> ChatLine = (_, _) => { };
    /// <summary>PlaySystemSound(name, "").</summary>
    public Action<string> Sound = _ => { };
    /// <summary>FUN_140d73c60 / ShowMessageBox: the box shown.</summary>
    public Action<MessageBoxData> ShowBox = MessageBoxQueue.Show;

    /// <summary>The arena dialog 0x4ed1 when it is open.</summary>
    public Func<IndividualPvPDialogController> ArenaDialog = () => null;
    /// <summary>The ranking dialog 0x4e9a (opened first with <c>open</c>), null when it is not there.</summary>
    public Func<bool, PvPRankingDialogController> RankingDialog = _ => null;
    /// <summary>The result dialog 0x4e9b (opened first with <c>open</c>), null when it is not there.</summary>
    public Func<bool, PvPResultDialogController> ResultDialog = _ => null;
    /// <summary>The guild dialog 0x4e4f's UpdateBelongGuildText when it is open.</summary>
    public Action GuildTargetChanged = () => { };
    /// <summary>The rank duel lobby 0x4f04 when it is open (Unk_RankDialog).</summary>
    public Func<RankPvPDialogController> RankDuelDialog = () => null;
    /// <summary>The rank duel result dialog 0x4f05 (opened first with <c>open</c> when it is closed), null when it is not there.</summary>
    public Func<bool, PvPRankDuelResultDialogController> RankDuelResultDialog = _ => null;
    /// <summary>The etc option m_observer (informRankDuelMatchingObserve).</summary>
    public Func<bool> ObserveFlag = () => false;
    /// <summary>The event intro 0x4f06 when it is loaded (Unk_RankDialog; the game scene loads it).</summary>
    public Func<EventIntroduceController> EventIntroduce = () => null;

    /// <summary>The rank duel sounds (pvprankduelcomponent.cpp DAT_143ac4828, DAT_143ac4880, DAT_143ac4888).</summary>
    public const string RankDuelMatchedSound = "guildBattle_MatchingSuccess", RankDuelFailedSound = "guildBattle_MatchingFail";
    /// <summary>The rank duel join and observe boxes: SetTimer(0xf, 1, common 0x2b8).</summary>
    public const int RankDuelBoxSeconds = 0xf;
    /// <summary>The intro sounds, a system and a voice sound each (pvprankduelcomponent.cpp DAT_143ac4898-DAT_143ac48f0): 0x1b round,
    /// 0x1a fight, 0x1c win, 0x1d lose, 0x1e draw, 0x1f perfect (the data spells it "Pefect").</summary>
    public static readonly (string System, string Voice) RoundSounds = ("System_GetReady_01", "Voice_GetReady_01"),
        FightSounds = ("System_Fight_01", "Voice_Fight_01"), WinSounds = ("System_YouWin_01", "Voice_YouWin_01"),
        LoseSounds = ("System_YouLose_01", "Voice_YouLose_01"), DrawSounds = ("System_Draw_01", "Voice_Draw_01"),
        PerfectSounds = ("System_Pefect_01", "Voice_Pefect_01");

    /// <summary>The last mode 11 box, for checks.</summary>
    public MessageBoxData LastMatchedBox { get; private set; }
    /// <summary>The last rank duel join or observe box, for checks.</summary>
    public MessageBoxData LastRankDuelBox { get; private set; }

    /// <summary>
    /// The arena modes after <see cref="PvpManager.Apply"/>, with the state before it: 9 refreshes the arena dialog, adds common
    /// 0x42b as a chat line of kind 0x14 and plays guildBattle_Apply; 10 refreshes it and adds common 0x42c only when the state was 1
    /// (registered); 11 refreshes it and shows the matched box (type 1, common 0x42d, tag "individualArenaJoin": its yes joins through
    /// SendCancelRequest) with a 25 second countdown line of common 0x2b8, no input block, modaless and Enter not answering it;
    /// 12 updates the dialog's wait time labels.
    /// </summary>
    public void OnArena(PvpMessage m, int before)
    {
        switch (m)
        {
            case PvpArenaRegistered:
                RefreshArenaDialog();
                ChatLine(Common(RegisteredLine), LineKind);
                Sound(RegisteredSound);
                break;
            case PvpArenaCancelled:
                RefreshArenaDialog();
                if (before == 1) ChatLine(Common(CancelledLine), LineKind);
                break;
            case PvpArenaMatched:
            {
                RefreshArenaDialog();
                var box = MessageBoxQueue.Create(1, Common(MatchedBox), null, MessageBoxController.IndividualArenaJoinTag);
                box.SetTimer(MatchedSeconds, 1, Common(MatchedCountdown));
                box.NoInputBlock = true;       // FUN_141a02460(1)
                box.Modaless = true;           // SetModaless(1)
                box.EnterAllowed = false;      // FUN_141a024a0(0)
                LastMatchedBox = box;
                ShowBox(box);
                break;
            }
            case PvpWaitTimes:
                ArenaDialog()?.UpdateWaitTimeLabels();
                break;
        }
    }

    /// <summary>RefreshIndividualPvPDialog (@0x1417398d0, scenestategame.cpp:4965): the open arena dialog's buttons and effect.</summary>
    void RefreshArenaDialog() => ArenaDialog()?.Refresh();

    /// <summary>Mode 0x11 (:5063-5068): a zero result shows the s_rank_duel_ui_error_in_arena_field box.</summary>
    public void OnArenaFieldResult(PvpArenaFieldResult m)
    {
        if (m.Result == 0) ShowBox(MessageBoxQueue.Create(0, CommonByKey(ArenaFieldErrorKey), null, ""));
    }

    /// <summary>Mode 4: CGuildManager::SetTargetGuildAndNotify (@0x1413bc250, guildmanager.cpp:1221), after the target guild is held:
    /// the box of common 0x3c8, then the open guild dialog's UpdateBelongGuildText.</summary>
    public void OnTargetGuild()
    {
        ShowBox(MessageBoxQueue.Create(0, Common(TargetGuildBox), null, ""));
        GuildTargetChanged();
    }

    /// <summary>
    /// The ranking modes after the list took them, with the own row's rank before and after: 0x67 opens the ranking dialog when it is
    /// closed and refreshes it, and an open result dialog takes the own PvP info (not on the global protocol) and the rows between the two ranks; 0x68 (the
    /// last result, <paramref name="from"/> its rank) opens the result dialog when it is closed and sets the last result; 0x6a
    /// refreshes an open ranking dialog and the rows of an open result dialog, opening neither.
    /// </summary>
    public void OnRanking(PvpMessage m, int from, int to)
    {
        switch (m)
        {
            case PvpRankRow:
            {
                RankingDialog(true)?.Refresh();
                if (ResultDialog(false) is { } result)
                {
                    if (!Gms2) result.ApplyOwnPvpInfo();
                    result.UpdateRows(from, to);
                }
                break;
            }
            case PvpLastRank:
                if (ResultDialog(true) is not { } over) break;
                over.UpdateMovedRows();
                over.SetLastResult(from);
                break;
            case PvpDamage:
                RankingDialog(false)?.Refresh();
                ResultDialog(false)?.UpdateRows(from, to);
                break;
        }
    }

    /// <summary>
    /// CPvpRankDuelComponent::OnMessage (@0x140dbde70, pvprankduelcomponent.cpp:234-423) after <see cref="PvpManager.Apply"/> took
    /// the values, the lobby 0x4f04 only when it is open: 0xe refreshes its buttons and plays guildBattle_Apply; 0xf refreshes
    /// them; 0x10 matched refreshes them and, with the lobby open, shows the join box (type 0, s_rank_duel_matching_complete, the
    /// lobby listening, tag rankArenaJoin, a 15 second countdown of common 0x2b8, no input block, modaless, Enter and Escape not
    /// answering it, the one button s_rank_duel_immediately_join), then plays guildBattle_MatchingSuccess; 0x10 failed refreshes
    /// them, shows s_rank_duel_matching_fail and plays guildBattle_MatchingFail; 0x16 refreshes the own record and 0x17 the record
    /// and the rows; 0x19, only while idle with the observe option on and the lobby open, shows the observe box (type 1,
    /// s_rank_duel_matching_complete_to_observe, tag rankArenaObserve, the same countdown, no input block, modaless, Enter not
    /// answering it); 0x12 opens the result dialog 0x4f05 when it is closed and gives it the result (FUN_140f90b10); 0x1b and
    /// 0x1a/0x1c-0x1f, only with the event intro 0x4f06 loaded, show its round (the round number, the time), fight, win, lose,
    /// draw or perfect intro, then play the intro's system and voice sounds.
    /// </summary>
    public void OnRankDuel(PvpMessage m)
    {
        var lobby = RankDuelDialog();
        switch (m)
        {
            case PvpRankDuelRegistered:
                lobby?.UpdateRegisterButtons();
                Sound(RegisteredSound);
                break;
            case PvpRankDuelUnregistered:
                lobby?.UpdateRegisterButtons();
                break;
            case PvpRankDuelMatch { Matched: true }:
                if (lobby != null)
                {
                    lobby.UpdateRegisterButtons();
                    var box = MessageBoxQueue.Create(0, CommonByKey("s_rank_duel_matching_complete"), lobby, RankPvPDialogController.JoinTag);
                    box.SetTimer(RankDuelBoxSeconds, 1, Common(MatchedCountdown));
                    box.NoInputBlock = true;       // FUN_141a02460(1)
                    box.Modaless = true;
                    box.EnterAllowed = false;      // FUN_141a024a0(0)
                    box.NoEscape = true;           // FUN_141a024c0
                    box.SetButtonLabels(CommonByKey("s_rank_duel_immediately_join"), "", "");
                    LastRankDuelBox = box;
                    ShowBox(box);
                }
                Sound(RankDuelMatchedSound);
                break;
            case PvpRankDuelMatch:
                lobby?.UpdateRegisterButtons();
                ShowBox(MessageBoxQueue.Create(0, CommonByKey("s_rank_duel_matching_fail"), null, ""));
                Sound(RankDuelFailedSound);
                break;
            case PvpRankDuelOwnRecord:
                lobby?.UpdateOwnRecord();
                break;
            case PvpRankDuelRecords:
                lobby?.UpdateOwnRecord();
                lobby?.UpdateHistoryRows();
                break;
            case PvpRankDuelResult result:
                RankDuelResultDialog(true)?.SetResult(result);
                break;
            case PvpRankDuelRound round:
            {
                if (EventIntroduce() is not { } intro) break;
                intro.OnRound(round.Round, round.DurationMs);
                IntroSounds(RoundSounds);
                break;
            }
            case PvpRankDuelBanner banner:
            {
                if (EventIntroduce() is not { } intro) break;
                var sounds = banner.BannerMode switch { 0x1a => FightSounds, 0x1c => WinSounds, 0x1d => LoseSounds, 0x1e => DrawSounds, 0x1f => PerfectSounds, _ => default };
                if (sounds.System == null) break;
                switch (banner.BannerMode)
                {
                    case 0x1a: intro.OnFight(banner.Value); break;
                    case 0x1c: intro.OnWin(banner.Value); break;
                    case 0x1d: intro.OnLose(banner.Value); break;
                    case 0x1e: intro.OnDraw(banner.Value); break;
                    default: intro.OnPerfect(banner.Value); break;
                }
                IntroSounds(sounds);
                break;
            }
            case PvpRankDuelObserve:
            {
                if (Pvp.RankDuel.State != 0 || !ObserveFlag() || lobby == null) break;
                var box = MessageBoxQueue.Create(1, CommonByKey("s_rank_duel_matching_complete_to_observe"), lobby, RankPvPDialogController.ObserveTag);
                box.SetTimer(RankDuelBoxSeconds, 1, Common(MatchedCountdown));
                box.NoInputBlock = true;
                box.Modaless = true;
                box.EnterAllowed = false;
                LastRankDuelBox = box;
                ShowBox(box);
                break;
            }
        }
    }

    /// <summary>RANK_SFX twice: PlaySystemSound(system, "") then PlaySystemSound(voice, "").</summary>
    void IntroSounds((string System, string Voice) sounds)
    {
        Sound(sounds.System);
        Sound(sounds.Voice);
    }
}
