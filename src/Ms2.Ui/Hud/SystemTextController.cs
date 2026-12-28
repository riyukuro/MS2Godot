using Ms2.Avm2;
using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>
/// UISystemText (ms2/client/ms2/uisystemtext.cpp, "SystemText", UI id 0x4e41, a UIHeadUpDisplay), the C++ side of
/// uisystemtext: the HUD's system lines across the upper middle of the screen (the red warnings, the info, quest, GM,
/// letter, emergency, interact and guild megaphone lines, the AI warning). The movie's SystemText entity queues, plays
/// and fades each line; this side picks the AS method by the message type and parks a message shown before the movie
/// is loaded.
/// <para>By default (<see cref="ClassicBanners"/> false), the host improves delivery without replacing the movie:
/// warnings and quest updates run on separate timers instead of sharing one 800 ms timer; repeating an active warning
/// pulses it in place with an <c>xN</c> counter instead of re-queueing; rapid quest updates queue in FIFO order
/// (coalescing repeated progress counts for the same objective) instead of overwriting a single backup string;
/// consecutive <see cref="Warning2"/> lines deduplicate; and queued <see cref="Info"/>, <see cref="Info2"/>,
/// <see cref="Warning2"/> and <see cref="Letter"/> backlogs jump smoothly from their hold plateau to their native
/// fade-out frames so multi-notice bursts drain promptly. Setting <see cref="ClassicBanners"/> true restores the
/// untouched original movie timing and queues.</para>
/// vfunc_3's own part runs at a field unload (<see cref="ForgetParked"/>). STILL-OPEN: CUIService::HideWorldUI /
/// ShowWorldUI's calls of vfunc_2 / vfunc_3 (uiservice.cpp:960, :995) are not ported: this HUD has no world UI hide.
/// </summary>
public sealed class SystemTextController : UiController
{
    public override string Movie => "uisystemtext";       // GetSwfFileName: "UI" + GetTypeName (uiswfentity.cpp:100)
    protected override string EntityMethod => "appendWarningMessage";
    protected override bool IsDialog => false;              // a UIHeadUpDisplay
    public override int LoadLayer => CommonDepth.SystemText;   // m_2c = 0x24 (uisystemtext.cpp:140)
    public override int MovieGroup => PostDisplayGroup;          // m_28 = 3 (uisystemtext.cpp:139)
    public override string TypeName => "SystemText";        // GetTypeName (:149)

    /// <summary>The message types ShowMessage takes (the AS method each one calls, :236).</summary>
    public const int Warning = 1, Warning2 = 2, Info = 3, Info2 = 4, Quest = 5, Gm = 6, FieldName = 7, Letter = 8,
        Emergency = 9, Interact = 10, GuildMegaphone = 11, AiWarning = 0xc;

    /// <summary>Enhanced delivery timing constants (ms) when <see cref="ClassicBanners"/> is false.</summary>
    public const uint WarningHoldMs = 1400, WarningBacklogHoldMs = 900, WarningFadeHoldMs = 800;
    /// <summary>How long the last red line stands before it fades on a phone, whose screen is small and half under a hand: it is gone when an
    /// information line would be.</summary>
    public const uint PhoneWarningHoldMs = 2200;
    /// <summary>How long a red line stands that none waits behind (ms).</summary>
    public uint WarningHold = WarningHoldMs;
    /// <summary>
    /// Hold and fade durations (ms) for quest banners in enhanced mode. Queued quest updates roll immediately on
    /// <c>m_rollingComplete</c> (~333 ms / 20 frames, matching retail <c>onRollingQuest</c>) while <c>step2</c> keeps
    /// the prior quest line readable; once the queue drains, <see cref="QuestHoldMs"/> holds the final line before
    /// <see cref="QuestFadeHoldMs"/> fades it out.
    /// </summary>
    public const uint QuestHoldMs = 1400, QuestFadeHoldMs = 800;
    const int MaxQuestQueue = 32, MaxWarningQueue = 32;

    // 1-based keyframes of uisystemtext.gfx (60 FPS) where each banner's hold plateau transitions into its native fade-out.
    const int InfoFadeFrame = 167, InfoHoldBacklog2 = 66, InfoHoldBacklog1 = 78;
    const int LetterFadeFrame = 212, LetterHoldBacklog2 = 56, LetterHoldBacklog1 = 76;
    const int Info2FadeFrame = 110, Info2HoldBacklog2 = 62, Info2HoldBacklog1 = 74;
    const int Warn2FadeFrame = 110, Warn2HoldBacklog2 = 62, Warn2HoldBacklog1 = 74;

    /// <summary>GetTickCountMs2: the millisecond tick the timed messages expire by.</summary>
    public Func<uint> TickMs = () => 0;
    /// <summary>When true (or when <see cref="IsClassicBanners"/> returns true), runs the original movie's shared 800 ms timer and queues untouched.</summary>
    public bool ClassicBanners { get; set; }
    /// <summary>Optional live setting reader for <see cref="ClassicBanners"/> (overrides the property when set).</summary>
    public Func<bool> IsClassicBanners;
    /// <summary>The target HP bar (UIUpperHpBar, 0x4e3d) the lines are placed under (vfunc_43).</summary>
    public UiController UpperHpBar;
    /// <summary>PlaySystemSound(key, ""): the emergency line plays "emergency_notice" (s_emergencyNotice, :160).</summary>
    public event Action<string> SystemSound;
    /// <summary>A window over the whole screen that says the warnings itself takes one; false = the line shows it as ever.</summary>
    public Func<string, bool> SaidByWindow;
    /// <summary>Raised whenever a system message (including timed AI warnings) is shown on screen, with its resolved text.</summary>
    public event Action<string> MessageShown;

    int parkedType;             // m_70: the parked message's type, 0 = none
    string parkedText = "";     // m_78
    uint parkedExpiry;          // m_80: the parked timed message's expiry tick
    readonly SortedDictionary<int, uint> timed = new();     // m_88: type -> expiry tick (std::map<int, unsigned int>)
    readonly List<int> expiredTimed = new();

    /// <summary>What shows the lines; null while nothing is loaded.</summary>
    ISystemLines lines;
    /// <summary>The lines drawn without the movie; null while the movie shows them.</summary>
    public NativeSystemText Native => lines as NativeSystemText;
    bool lastClassic;

    // Independent warning state (enhanced mode).
    readonly List<string> warningQueue = new();
    string activeWarningRaw;
    int activeWarningCount;
    bool warnTimerActive, warningStep2Active;
    uint warnDeadlineMs;

    // Independent quest state (enhanced mode).
    readonly List<string> questQueue = new();
    bool questActive;
    uint questDeadlineMs;

    // Consecutive Warning2 dedup and backlog acceleration tracking.
    string lastWarning2Text;
    bool backlogActive;

    bool UseClassic => IsClassicBanners?.Invoke() ?? ClassicBanners;

    /// <summary>
    /// Formats a warning with an <c>xN</c> repeat suffix when <paramref name="count"/> exceeds 1.
    /// When <paramref name="text"/> ends with closing HTML tags (e.g. <c>&lt;/b&gt;&lt;/font&gt;</c>), inserts
    /// <c> xN</c> inside the trailing closing tags so styling applies to the counter too.
    /// </summary>
    public static string FormatRepeatWarning(string text, int count)
    {
        if (count <= 1) return text ?? "";
        text ??= "";
        int insertAt = text.Length;
        while (insertAt > 0 && char.IsWhiteSpace(text[insertAt - 1])) insertAt--;
        int endNonWs = insertAt;
        while (insertAt >= 4 && text[insertAt - 1] == '>')
        {
            int open = text.LastIndexOf("</", insertAt - 2, StringComparison.Ordinal);
            if (open < 0) break;
            bool validTag = open + 2 < insertAt - 1;
            for (int k = open + 2; k < insertAt - 1 && validTag; k++)
            {
                char ch = text[k];
                if (ch == '<' || ch == '>' || char.IsWhiteSpace(ch)) validTag = false;
            }
            if (!validTag) break;
            insertAt = open;
            while (insertAt > 0 && char.IsWhiteSpace(text[insertAt - 1])) insertAt--;
        }
        if (insertAt < endNonWs)
            return string.Concat(text.AsSpan(0, insertAt), " x", count.ToString(System.Globalization.CultureInfo.InvariantCulture), text.AsSpan(insertAt));
        return $"{text} x{count}";
    }

    /// <summary>
    /// Extracts a coalescing key for quest progress lines ending in a numeric counter such as <c>(3/8)</c> or <c>3/8</c>,
    /// so rapid updates for the same objective replace the queued count with the latest one while distinct objectives stay queued.
    /// Returns null when the line has no trailing <c>N/M</c> counter.
    /// </summary>
    public static string QuestObjectiveKey(string text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        int end = text.Length;
        while (end > 0 && char.IsWhiteSpace(text[end - 1])) end--;
        if (end == 0) return null;
        bool parens = text[end - 1] == ')';
        int i = parens ? end - 1 : end;
        int denEnd = i;
        while (i > 0 && char.IsAsciiDigit(text[i - 1])) i--;
        if (i == denEnd) return null;
        int denStart = i;
        while (i > 0 && char.IsWhiteSpace(text[i - 1])) i--;
        if (i == 0 || text[i - 1] != '/') return null;
        i--;
        while (i > 0 && char.IsWhiteSpace(text[i - 1])) i--;
        int numEnd = i;
        while (i > 0 && char.IsAsciiDigit(text[i - 1])) i--;
        if (i == numEnd) return null;
        if (parens)
        {
            while (i > 0 && char.IsWhiteSpace(text[i - 1])) i--;
            if (i == 0 || text[i - 1] != '(') return null;
            i--;
        }
        else if (i > 0 && !char.IsWhiteSpace(text[i - 1]) && text[i - 1] != ':' && text[i - 1] != '-')
        {
            return null;
        }
        while (i > 0 && char.IsWhiteSpace(text[i - 1])) i--;
        if (i == 0) return null;
        return string.Concat(text.AsSpan(0, i), "|/", text.AsSpan(denStart, denEnd - denStart));
    }

    /// <summary>Number of queued quest updates waiting to roll onto screen (for tests).</summary>
    public int PendingQuestCount => questQueue.Count;
    /// <summary>Number of distinct queued warnings waiting behind the active warning (for tests).</summary>
    public int PendingWarningCount => warningQueue.Count;
    /// <summary>Current repeat count of the active warning (0 when no warning is active).</summary>
    public int ActiveWarningCount => activeWarningCount;

    static bool TickReached(uint now, uint deadline) => unchecked((int)(now - deadline)) >= 0;

    void ResetEnhancedState()
    {
        warningQueue.Clear();
        activeWarningRaw = null;
        activeWarningCount = 0;
        warnTimerActive = false;
        warningStep2Active = false;
        questQueue.Clear();
        questActive = false;
        lastWarning2Text = null;
        backlogActive = false;
    }

    void TakeLines()
    {
        var kept = carried;
        carried = null;
        if (kept == null) { ResetEnhancedState(); lastClassic = UseClassic; }
        lines = null;
        if (!Loaded || Host.Entity is not AsObject) return;
        lines = PartHost == null ? new MovieSystemLines(Host) : new NativeSystemText(Host, PartHost.Entity, () => TickMs());
        if (kept != null) SayAgain(kept);
    }

    /// <summary>What was said of each type and has not gone yet, the oldest first: the one that shows and those that wait.</summary>
    readonly List<string>[] said = Enumerable.Range(0, AiWarning + 1).Select(static _ => new List<string>()).ToArray();
    int emergencyOption;
    /// <summary>The lines on the way from the movie to the native part or back: the texts, and the frame the first one is at.</summary>
    List<(int Type, string Text, int Frame)> carried;

    void Say(int type, string text, int option = 0)
    {
        bool plays = Plays(type);
        int waited = lines.Waiting(type);
        // the news end the field's name, unless it waits for them
        if (type == Info && !plays) said[FieldName].Clear();
        lines.Say(type, text, option);
        if (type == Emergency) emergencyOption = option;
        var all = said[type];
        // the one that shows does not take turns: a new one is in its place
        if (type is Gm or Interact or Emergency or FieldName or Quest) all.Clear();
        else if (plays && lines.Waiting(type) == waited) return;        // the same again
        all.Add(text);
        KeepLast(all, lines.Waiting(type) + 1);
    }

    static void KeepLast(List<string> all, int n)
    {
        if (all.Count > n) all.RemoveRange(0, all.Count - n);
    }

    /// <summary>
    /// Ours: the lines are about to change between the movie and the native part, by the option: what shows and what waits goes on
    /// there after the load, from where it is, without its sound and without being told again. A field's unload keeps nothing.
    /// </summary>
    public void KeepLines()
    {
        if (!Loaded || lines == null) return;
        carried = new();
        for (int type = Warning; type <= AiWarning; type++)
        {
            if (type is Warning or Quest) continue;
            bool plays = Plays(type);
            var all = said[type];
            KeepLast(all, lines.Waiting(type) + (plays || type == FieldName && Plays(Info) ? 1 : 0));
            for (int i = 0; i < all.Count; i++) carried.Add((type, all[i], i == 0 && plays ? lines.Frame(type) : 0));
        }
        if (activeWarningRaw != null) carried.Add((Warning, FormatRepeatWarning(activeWarningRaw, activeWarningCount), lines.Frame(Warning)));
        else if (lastClassic)
        {
            var waiting = lines.TakeWarnings();
            if (lines.WarningNow.Length > 0) carried.Add((Warning, lines.WarningNow, lines.Frame(Warning)));
            foreach (string w in waiting) carried.Add((Warning, w, 0));
        }
        else warningStep2Active = warnTimerActive = false;      // it was leaving
        if (Plays(Quest) && lines.QuestNow is { Length: > 0 } quest)
        {
            carried.Add((Quest, quest, lines.Frame(Quest)));
            // while they roll one more waits, the last that was said
            if (!lines.QuestRolled && said[Quest].Count > 0 && said[Quest][^1] is { Length: > 0 } waits && waits != quest) carried.Add((Quest, waits, 0));
        }
        else questActive = false;
    }

    // the frames in which a warning and a quest's line come to a stand, and the loop of the AI warning
    const int WarningStandsAt = 15, QuestStandsAt = 21;

    void SayAgain(List<(int Type, string Text, int Frame)> kept)
    {
        foreach (var (type, text, frame) in kept)
        {
            lines.Say(type, text, type == Emergency ? emergencyOption : 0);
            if (!lastClassic && (type is Warning or Quest)) lines.StopClock();
            // a line that stands does so again by coming to its last frame
            int from = type switch { Warning => Math.Min(frame, WarningStandsAt - 1), Quest => Math.Min(frame, QuestStandsAt - 1), _ => frame };
            if (from > 2) lines.PlayFrom(type, from);
        }
        if (fieldNameHidden) lines.ShowFieldName(false);
    }

    bool Plays(int type) => lines.Frame(type) > 1;

    void SyncBannerMode()
    {
        bool classic = UseClassic;
        if (classic == lastClassic) return;
        lastClassic = classic;
        if (classic)
        {
            warningQueue.Clear();
            activeWarningRaw = null;
            activeWarningCount = 0;
            warnTimerActive = false;
            warningStep2Active = false;
            questQueue.Clear();
            questActive = false;
            backlogActive = false;
            lastWarning2Text = null;
            if (Plays(Warning) || Plays(Quest)) lines.StartClock();
            return;
        }
        lines.StopClock();
        uint now = TickMs();
        string step1 = lines.WarningNow, step2 = lines.WarningBefore;
        if (step1.Length > 0)
        {
            activeWarningRaw = step1;
            activeWarningCount = 1;
            warningStep2Active = step2.Length > 0;
            warnTimerActive = true;
            warnDeadlineMs = unchecked(now + WarningHold);
        }
        else if (step2.Length > 0 || Plays(Warning))
        {
            activeWarningRaw = null;
            activeWarningCount = 0;
            warningStep2Active = true;
            warnTimerActive = true;
            warnDeadlineMs = unchecked(now + WarningFadeHoldMs);
        }
        if (lines.TakeWarnings() is { Count: > 0 } waiting)
        {
            foreach (string queued in waiting)
            {
                if (queued.Length == 0 || queued == activeWarningRaw) continue;
                bool dup = false;
                for (int j = 0; j < warningQueue.Count; j++)
                    if (warningQueue[j] == queued) { dup = true; break; }
                if (!dup && warningQueue.Count < MaxWarningQueue)
                    warningQueue.Add(queued);
            }
            if (warningQueue.Count > 0 && !warnTimerActive)
            {
                warnTimerActive = true;
                warnDeadlineMs = now;
            }
        }
        questActive = Plays(Quest);
        if (questActive) questDeadlineMs = unchecked(now + QuestHoldMs);
        backlogActive = Plays(Info) || Plays(Letter) || Plays(Info2) || Plays(Warning2);
    }

    /// <summary>
    /// vfunc_3 (@0x141b15e80, uisystemtext.cpp:225) after UIHeadUpDisplay::vfunc_3's unload: the parked message is
    /// forgotten (m_78.Empty(), m_70 = 0; m_80 is left). UISceneGame::vfunc_56 (WorldUnLoadComplete, @0x141ac78f0) runs
    /// it at a field unload, so a line parked during the old field is not shown in the next one.
    /// </summary>
    public void ForgetParked()
    {
        parkedText = "";
        parkedType = 0;
        ResetEnhancedState();
        // ours: a timed line of the old field would take the first one of the new field with it
        timed.Clear();
        carried = null;
        foreach (var all in said) all.Clear();
    }

    /// <summary>The parked message (m_70, m_78), for the tests.</summary>
    public (int Type, string Text) Parked => (parkedType, parkedText);

    bool Loaded => Host?.Entity != null;     // MS2Ptr<ASGameEntity>(dynamic_cast(m_30)).get()

    /// <summary>TSingleton&lt;CReservedWordTable&gt;::ReplaceValueWords, run on every text before the movie gets it, with the
    /// local player's name; $male / $female take the local player's gender (ReservedWords.LocalPlayerGender).</summary>
    string ReplaceValueWords(string text) =>
        Model.Tables.ReservedWords.ReplaceValueWords(text, Model.ShownSelfName);

    /// <summary>
    /// OnLoadComplete (:155): UIObject's, then the parked message replayed: a timed one (type 0xc) only while before its
    /// expiry, with the time left, any other by ShowMessage(text, type, 0); the parked fields are cleared.
    /// </summary>
    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        if (carried == null) fieldNameHidden = false;        // a new movie shows it
        TakeLines();
        if (parkedType == 0) return;
        if (parkedType == AiWarning)
        {
            uint now = TickMs();
            if (now < parkedExpiry) ShowTimedMessage(parkedText, parkedType, (int)(parkedExpiry - now));
        }
        else ShowMessage(parkedText, parkedType, 0);
        parkedText = "";
        parkedType = 0;
        parkedExpiry = 0;
    }

    /// <summary>
    /// vfunc_15 (:177), each frame: with the movie loaded, the timed messages past their expiry are erased; an expired
    /// AI warning first calls the movie's onAiWarningMessage (the next queued line, or the fade). In enhanced mode, also
    /// drives the independent warning and quest timers, drains the quest FIFO queue, and accelerates backlogged info/letter
    /// clips smoothly into their native fade-out frames (0 B/frame when idle).
    /// </summary>
    public void Process()
    {
        if (!Loaded || lines == null) return;
        SyncBannerMode();
        bool hasTimed = timed.Count > 0;
        bool hasEnhanced = !lastClassic && (warnTimerActive || questActive || questQueue.Count > 0 || backlogActive);
        if (!hasTimed && !hasEnhanced) return;

        uint now = TickMs();
        if (hasTimed)
        {
            expiredTimed.Clear();
            foreach (var kv in timed)
                if (kv.Value <= now) expiredTimed.Add(kv.Key);
            for (int i = 0; i < expiredTimed.Count; i++)
            {
                int type = expiredTimed[i];
                if (type == AiWarning) lines.EndAiWarning();
                timed.Remove(type);
            }
        }
        if (!hasEnhanced || lastClassic) return;

        if (warnTimerActive && TickReached(now, warnDeadlineMs))
            AdvanceWarning(now);
        if (questQueue.Count > 0 || questActive)
            AdvanceQuest(now);
        if (backlogActive)
            AccelerateBacklogs();
    }

    void AdvanceWarning(uint now)
    {
        if (warningQueue.Count > 0)
        {
            string next = warningQueue[0];
            warningQueue.RemoveAt(0);
            bool hadStep1 = lines.WarningNow.Length > 0;
            activeWarningRaw = next;
            activeWarningCount = 1;
            warningStep2Active = hadStep1;
            Say(Warning, next);
            lines.StopClock();
            if (hadStep1) lines.RollWarnings();
            warnDeadlineMs = unchecked(now + (warningQueue.Count > 0 ? WarningBacklogHoldMs : WarningHold));
            if (next.Length > 0) MessageShown?.Invoke(next);
            return;
        }
        if (activeWarningRaw != null)
        {
            activeWarningRaw = null;
            activeWarningCount = 0;
            warningStep2Active = true;
            lines.RollWarnings();
            warnDeadlineMs = unchecked(now + WarningFadeHoldMs);
            return;
        }
        if (warningStep2Active)
        {
            warningStep2Active = false;
            warnTimerActive = false;
            // First tick clears step2 text; second sees emptyWarning() == true and stops m_gameWarnMessage on frame 1.
            lines.RollWarnings();
            lines.RollWarnings();
        }
        else
        {
            warnTimerActive = false;
        }
    }

    void AdvanceQuest(uint now)
    {
        if (questQueue.Count == 0 && (!questActive || !TickReached(now, questDeadlineMs))) return;
        if (!lines.QuestRolled) return;
        if (questQueue.Count > 0)
        {
            string next = questQueue[0];
            questQueue.RemoveAt(0);
            Say(Quest, next);
            lines.StopClock();
            questActive = true;
            questDeadlineMs = unchecked(now + QuestHoldMs);
            if (next.Length > 0) MessageShown?.Invoke(next);
            return;
        }
        if (!questActive || !TickReached(now, questDeadlineMs)) return;
        lines.RollQuests();
        lines.StopClock();
        if (!Plays(Quest)) questActive = false;
        else questDeadlineMs = unchecked(now + QuestFadeHoldMs);
    }

    void AccelerateBacklogs()
    {
        bool any = false;
        any |= CheckBacklog(Info, InfoHoldBacklog2, InfoHoldBacklog1, InfoFadeFrame);
        any |= CheckBacklog(Letter, LetterHoldBacklog2, LetterHoldBacklog1, LetterFadeFrame);
        any |= CheckBacklog(Info2, Info2HoldBacklog2, Info2HoldBacklog1, Info2FadeFrame);
        bool warn2Playing = CheckBacklog(Warning2, Warn2HoldBacklog2, Warn2HoldBacklog1, Warn2FadeFrame);
        if (!warn2Playing) lastWarning2Text = null;
        any |= warn2Playing;
        if (!any) backlogActive = false;
    }

    bool CheckBacklog(int type, int holdAt2, int holdAt1, int fadeFrame)
    {
        int frame = lines.Frame(type);
        if (frame <= 1) return false;
        int pending = lines.Waiting(type);
        if (pending >= 2 && frame >= holdAt2 && frame < fadeFrame || pending == 1 && frame >= holdAt1 && frame < fadeFrame)
            lines.PlayFrom(type, fadeFrame);
        return true;
    }

    void ShowWarningEnhanced(string filtered)
    {
        if (filtered.Length == 0) return;
        uint now = TickMs();
        if (activeWarningRaw != null && activeWarningRaw == filtered)
        {
            activeWarningCount++;
            lines.RenewWarning(FormatRepeatWarning(filtered, activeWarningCount));
            lines.StopClock();
            warningStep2Active = false;
            warnTimerActive = true;
            if (warningQueue.Count == 0)
                warnDeadlineMs = unchecked(now + WarningHold);
            return;
        }
        if (activeWarningRaw == null)
        {
            activeWarningRaw = filtered;
            activeWarningCount = 1;
            warningStep2Active = false;
            Say(Warning, filtered);
            lines.StopClock();
            warnTimerActive = true;
            warnDeadlineMs = unchecked(now + WarningHold);
            MessageShown?.Invoke(filtered);
            return;
        }
        for (int i = 0; i < warningQueue.Count; i++)
            if (warningQueue[i] == filtered) return;
        if (warningQueue.Count < MaxWarningQueue)
            warningQueue.Add(filtered);
        uint fastDeadline = unchecked(now + WarningBacklogHoldMs);
        if (TickReached(fastDeadline, warnDeadlineMs) == false)
            warnDeadlineMs = fastDeadline;
    }

    void ShowQuestEnhanced(string filtered)
    {
        uint now = TickMs();
        if (lines.QuestRolled && questQueue.Count == 0)
        {
            Say(Quest, filtered);
            lines.StopClock();
            questActive = true;
            questDeadlineMs = unchecked(now + QuestHoldMs);
            if (filtered.Length > 0) MessageShown?.Invoke(filtered);
            return;
        }
        string objKey = QuestObjectiveKey(filtered);
        if (objKey != null)
        {
            for (int i = 0; i < questQueue.Count; i++)
            {
                if (QuestObjectiveKey(questQueue[i]) == objKey)
                {
                    questQueue[i] = filtered;
                    return;
                }
            }
        }
        else
        {
            for (int i = 0; i < questQueue.Count; i++)
                if (questQueue[i] == filtered) return;
        }
        if (questQueue.Count < MaxQuestQueue)
            questQueue.Add(filtered);
    }

    /// <summary>
    /// vfunc_43 (:201): the movie aligned top centre (ASDisplayObject::vfunc_2(1, 0, top)); the top is 100, or, when the
    /// upper HP bar's movie is loaded, its root's y + ceil(height) (GetHeightCeil, asdisplayobject.cpp:546) + 10.
    /// </summary>
    public override void Layout(double stageW, double stageH)
    {
        if (!Loaded) return;
        int top = 100;
        if (UpperHpBar?.Host?.Entity != null) top = (int)(UpperHpBar.Bottom + 10.0f);
        Host.Align(Host.Entity, 1, 0, top);
    }

    bool fieldNameHidden;

    /// <summary>
    /// Ours: takes the field name's banner off the screen while a phone's window has all of it, also one already playing;
    /// the notices of the same movie stay. The banner's time runs on, so a window closed early shows the rest.
    /// </summary>
    public void HideFieldName(bool hide)
    {
        if (hide == fieldNameHidden || lines == null) return;
        fieldNameHidden = hide;
        lines.ShowFieldName(!hide);
    }

    /// <summary>
    /// GFxSceneService::FUN_1422b9ea0 (@0x1422B9EA0, gfxsceneservice.cpp:91-99): true while a cutscene (0x6200041) or
    /// in-game cinematic play (0x620007f) sub-scene is active, which makes CUIService::GetFieldNameId return 0.
    /// </summary>
    public static bool SuppressesFieldNameSubScene(int subSceneId) => subSceneId is 0x6200041 or 0x620007f;

    /// <summary>
    /// CUIService::FUN_141adba40 (@0x141adba40, uiservice.cpp:1346-1360) and CUIService::GetFieldNameId (@0x141aec350,
    /// uiservice.cpp:1484-1492): on field entry, when no cinematic sub-scene is active and the field's &lt;ui fieldName&gt;
    /// (<paramref name="fieldNameId"/>) is non-zero, feeds <see cref="FieldName"/> (7) with
    /// CubeMapInformationService::FUN_1410c3330 (cubemapinformationservice_3.cpp:1602: the house name if non-empty, else
    /// the map name). Returns true when ShowMessage was called. Our addition: a house's name is often its owner's name, so streamer mode
    /// shows the map name in its place.
    /// </summary>
    public bool ShowFieldNameOnEntry(int fieldNameId, int subSceneId, string houseName, string mapName)
    {
        if (fieldNameId == 0 || SuppressesFieldNameSubScene(subSceneId)) return false;
        string house = ShownAddress(houseName);
        string text = house.Length != 0 ? house : (mapName ?? "");
        ShowMessage(text, FieldName, 0);
        return true;
    }

    /// <summary>
    /// ShowMessage (@0x141b15ec0): with the movie loaded, the AS method of the type gets the text after
    /// ReplaceValueWords; the emergency line (9) also gets the option and plays "emergency_notice". A type with no method
    /// (e.g. 0) returns silently without invoking AS, matching Scaleform Invoke("", ...). Without the movie the type and
    /// text are parked.
    /// </summary>
    public void ShowMessage(string text, int type, int option)
    {
        text ??= "";
        if (!Loaded)
        {
            parkedType = type;
            parkedText = text;
            return;
        }
        // Scaleform's Invoke("", ...) returns false silently (chatemoticoncli.cpp:235, scenestategame.cpp:9340 pass type 0 for chat-only notices).
        if (type is < Warning or > GuildMegaphone) return;
        string filtered = ReplaceValueWords(text);
        if (type == Warning && filtered.Length > 0 && SaidByWindow?.Invoke(filtered) == true) { MessageShown?.Invoke(filtered); return; }
        if (lines == null) TakeLines();
        SyncBannerMode();
        if (!lastClassic)
        {
            if (type == Warning) { ShowWarningEnhanced(filtered); return; }
            if (type == Quest) { ShowQuestEnhanced(filtered); return; }
            if (type == Warning2)
            {
                if (Plays(Warning2) && lastWarning2Text == filtered) return;
                lastWarning2Text = filtered;
                Say(type, filtered);
                backlogActive = true;
                if (filtered.Length > 0) MessageShown?.Invoke(filtered);
                return;
            }
            if (type is Info or Info2 or Letter)
            {
                Say(type, filtered);
                backlogActive = true;
                if (filtered.Length > 0) MessageShown?.Invoke(filtered);
                return;
            }
        }
        if (type == Emergency)
        {
            Say(type, filtered, option);
            SystemSound?.Invoke("emergency_notice");
        }
        else Say(type, filtered);
        if (filtered.Length > 0) MessageShown?.Invoke(filtered);
    }

    /// <summary>
    /// ShowTimedMessage (@0x141b16270): only the AI warning (0xc) has a method, appendAiWarningMessage. With the movie
    /// loaded the text goes to it; a timed message of the same type still up is ended first (onAiWarningMessage) and
    /// replaced, and the type expires at now + duration. Without the movie the type, text and expiry are parked.
    /// </summary>
    public void ShowTimedMessage(string text, int type, int duration)
    {
        text ??= "";
        uint expiry = unchecked((uint)duration + TickMs());
        if (!Loaded)
        {
            parkedType = type;
            parkedText = text;
            parkedExpiry = expiry;
            return;
        }
        if (type != AiWarning) return;
        string filtered = ReplaceValueWords(text);
        if (lines == null) TakeLines();
        Say(AiWarning, filtered);
        if (filtered.Length > 0) MessageShown?.Invoke(filtered);
        if (timed.ContainsKey(type))
        {
            lines.EndAiWarning();      // it->first == 0xc
            timed.Remove(type);
        }
        timed[type] = expiry;
    }

    /// <summary>The timed messages' expiry ticks (m_88), for the tests.</summary>
    public IReadOnlyDictionary<int, uint> Timed => timed;
}
