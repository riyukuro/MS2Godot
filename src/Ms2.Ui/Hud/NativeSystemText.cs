using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>
/// The system lines without their movie (ours): <see cref="SystemTextController"/> says what they show, a canvas draws them. Which
/// line replaces which, which wait, and all times are measured on the running movie of both data sets, frame by frame. Nothing runs
/// while no line shows.
/// </summary>
public sealed class NativeSystemText : NativeHudPart, ISystemLines
{
    public const double StageW = 1920, StageH = 1080;
    /// <summary>What the lines take in the clip's own space.</summary>
    public static readonly RectD Room = new(0, 0, 1920, 368);
    public const double FrameMs = 1000.0 / 60;
    /// <summary>The clock the warnings and the quest lines roll on by.</summary>
    const uint ClockMs = 800;

    /// <summary>One type's line: the frame of its timeline from 1, and the texts on it, the newest first.</summary>
    public sealed class Line
    {
        public int Type { get; init; }
        /// <summary>The frames from a text's start until the line is free again.</summary>
        internal int Lasts { get; init; }
        /// <summary>1: nothing shows.</summary>
        public int Frame { get; internal set; } = 1;
        internal bool Playing;
        public string Text { get; internal set; } = "";
        public string Before { get; internal set; } = "";
        public string Oldest { get; internal set; } = "";
        internal readonly Queue<string> Next = new();
        string last;

        /// <summary>The last of the texts that wait; null: none does.</summary>
        internal string LastWaiting => Next.Count == 0 ? null : last;
        internal void Queue(string text) => Next.Enqueue(last = text);

        internal void Start(string text, string before = "", string oldest = "", int from = 2) =>
            (Text, Before, Oldest, Frame, Playing) = (text, before, oldest, from, true);

        internal void End() => (Text, Before, Oldest, Frame, Playing) = ("", "", "", 1, false);
    }

    readonly AsDisplayObject clip;
    readonly Func<uint> now;
    readonly Line[] lines;
    NoticeClock steps;

    // the warnings and the quest lines as last handed on, which is not always what their clip still shows
    string warning = "", warningBefore = "";
    string quest = "", questBefore = "", questOldest = "", questWaits = "", fieldWaits;
    bool questRolls;
    double clock = -1;

    /// <summary>The emergency line's kind.</summary>
    public int EmergencyKind { get; private set; }
    /// <summary>The field's name is taken off the screen; its time runs on.</summary>
    public bool FieldNameHidden { get; private set; }

    protected override int TooltipId => -20;

    /// <summary>The lines in <paramref name="clip"/>; <paramref name="now"/>: the clock, in ms.</summary>
    public NativeSystemText(UiHost host, AsDisplayObject clip, Func<uint> now) : base(host, clip)
    {
        (this.clip, this.now, steps) = (clip, now, new(now()));
        lines = new Line[SystemTextController.AiWarning + 1];
        for (int i = 1; i < lines.Length; i++)
            lines[i] = new Line
            {
                Type = i,
                Lasts = i switch
                {
                    SystemTextController.Gm => 120, SystemTextController.FieldName => 150, SystemTextController.Letter => 245,
                    SystemTextController.Warning2 or SystemTextController.Info2 => 119, SystemTextController.Info => 179,
                    SystemTextController.Emergency => 561, SystemTextController.GuildMegaphone => 68, _ => 0,
                },
            };
    }

    public static NativePartHost NewHost(SystemTextController c)
    {
        var host = new NativePartHost(c, StageW, StageH);
        host.SetArea(Room);
        return host;
    }

    public Line Of(int type) => lines[type];

    /// <summary>A line is on the screen.</summary>
    public bool Showing
    {
        get
        {
            for (int i = 1; i < lines.Length; i++) if (lines[i].Frame > 1) return true;
            return false;
        }
    }

    /// <summary>A line has a text that is not faded out: the older ones of a line that stands have gone, but the lowest of the quests'.</summary>
    public bool Shows(int type)
    {
        var line = lines[type];
        if (line.Frame <= 1 || type == SystemTextController.FieldName && FieldNameHidden) return false;
        if (line.Text.Length > 0) return true;
        return type == SystemTextController.Quest ? line.Before.Length > 0 && line.Frame < QuestGone || line.Oldest.Length > 0 && line.Frame < QuestStands
            : line.Before.Length > 0 && line.Frame < WarningStands;
    }

    Phone.NoticeRoom? room;
    /// <summary>What a phone's screen leaves the lines; null: they stand where the client has them.</summary>
    public Phone.NoticeRoom? PhoneRoom
    {
        get => room;
        set
        {
            if (room == value) return;
            // back to the client's places every text is written again
            if (value == null) anew = true;
            room = value;
            Mark();
        }
    }

    bool anew;
    public override void MarkAll() { anew = true; Mark(); }

    /// <summary>All texts are to be written again (once): the size of the letters or of the screen's pixels changed.</summary>
    public bool TakeAnew() { bool was = anew; anew = false; return was; }

    public void Say(int type, string text, int option = 0)
    {
        var line = lines[type];
        switch (type)
        {
            case SystemTextController.Gm or SystemTextController.Interact:
                line.Start(text);
                break;
            case SystemTextController.Emergency:
                EmergencyKind = option;
                line.Start(text);
                break;
            case SystemTextController.FieldName:
                // it waits until the field's news are read
                if (lines[SystemTextController.Info].Playing) fieldWaits = text; else line.Start(text);
                break;
            case SystemTextController.Info:
                lines[SystemTextController.FieldName].End();
                // the same news twice in a row wait once
                if (!line.Playing) line.Start(text); else if (text != line.LastWaiting) line.Queue(text);
                break;
            case SystemTextController.Warning:
                if (warning.Length + line.Next.Count > 0)
                {
                    if (!line.Next.Contains(text)) line.Queue(text);
                    break;
                }
                (warning, warningBefore) = (text, "");
                line.Start(text);
                StartClock(true);
                break;
            case SystemTextController.Quest:
                SayQuest(text);
                break;
            default:
                if (line.Playing) line.Queue(text); else line.Start(text);
                break;
        }
        Mark();
    }

    public int Frame(int type) => lines[type].Frame;
    public int Waiting(int type) => lines[type].Next.Count;
    public void PlayFrom(int type, int frame) { lines[type].Frame = frame; Mark(); }

    public string WarningNow => warning;
    public string WarningBefore => warningBefore;

    public void RollWarnings()
    {
        var line = lines[SystemTextController.Warning];
        if (warning.Length + warningBefore.Length + line.Next.Count == 0) line.End();
        else
        {
            (warningBefore, warning) = (warning, line.Next.TryDequeue(out string next) ? next : "");
            line.Start(warning, warningBefore);
        }
        Mark();
    }

    public void RenewWarning(string text)
    {
        (warning, warningBefore) = (text, "");
        lines[SystemTextController.Warning].Start(text);
        Mark();
    }

    public List<string> TakeWarnings()
    {
        var next = lines[SystemTextController.Warning].Next;
        var taken = new List<string>(next);
        next.Clear();
        return taken;
    }

    public bool QuestRolled => !questRolls;
    public string QuestNow => quest;

    void SayQuest(string text)
    {
        if (questRolls) questWaits = text; else RollQuests(text);
    }

    public void RollQuests() { SayQuest(""); Mark(); }

    void RollQuests(string text)
    {
        var line = lines[SystemTextController.Quest];
        (questOldest, questBefore, quest) = (questBefore, quest, text);
        if (quest.Length + questBefore.Length + questOldest.Length == 0) { line.End(); return; }
        questRolls = true;
        StartClock(true);
        // the last one leaves where it stands
        bool alone = quest.Length == 0 && questOldest.Length == 0;
        line.Start(quest, questBefore, questOldest, alone ? QuestLeaves : 2);
        if (alone) questBefore = "";
    }

    /// <summary>The frames of the quest lines' timeline: they stand, the last one starts to leave, it is gone.</summary>
    const int QuestStands = 21, QuestLeaves = 22, QuestGone = 41;
    const int WarningStands = 15, AiLoopFrom = 15, AiLoopTo = 57, InteractGone = 181;

    public void StartClock() => StartClock(false);
    void StartClock(bool again) { if (again || clock < 0) clock = ClockMs; }
    public void StopClock() => clock = -1;

    void RollAll()
    {
        RollWarnings();
        SayQuest("");
        if (lines[SystemTextController.Warning].Frame == 1 && lines[SystemTextController.Quest].Frame == 1) StopClock();
    }

    public void EndAiWarning()
    {
        var line = lines[SystemTextController.AiWarning];
        if (line.Next.TryDequeue(out string next)) line.Start(next, line.Text); else line.End();
        Mark();
    }

    public void ShowFieldName(bool on) { FieldNameHidden = !on; Mark(); }

    /// <summary>A frame of the display.</summary>
    public void Step()
    {
        if (!Showing) { steps.Rest(now()); return; }
        for (int n = steps.Frames(now()); n > 0; n--) Turn();
    }

    /// <summary>A frame of the movie: its clock first, then each line's timeline.</summary>
    internal void Turn()
    {
        if (clock >= 0 && (clock -= FrameMs) < .01)
        {
            clock += ClockMs;
            RollAll();
        }
        // the field's name before the news, whose end starts it
        for (int i = lines.Length - 1; i > 0; i--) if (lines[i].Playing) Turn(lines[i]);
    }

    void Turn(Line line)
    {
        Mark();
        line.Frame++;
        switch (line.Type)
        {
            case SystemTextController.Warning:
                if (line.Frame >= WarningStands) line.Playing = false;
                return;
            case SystemTextController.AiWarning:
                if (line.Frame > AiLoopTo) line.Frame = AiLoopFrom;
                return;
            case SystemTextController.Interact:
                // the movie's clip stands on this frame, on which nothing is to be seen
                if (line.Frame >= InteractGone) line.End();
                return;
            case SystemTextController.Quest:
                if (line.Frame is not (QuestStands or QuestGone)) return;
                line.Playing = questRolls = false;
                if (questWaits.Length == 0) return;
                RollQuests(questWaits);
                questWaits = "";
                return;
            case SystemTextController.GuildMegaphone:
                if (line.Frame < line.Lasts + 2) return;
                string now = line.Next.TryDequeue(out string next) ? next : "";
                if (now.Length + line.Text.Length == 0) line.End(); else line.Start(now, line.Text);
                return;
        }
        if (line.Frame < line.Lasts + 2) return;
        if (line.Next.TryDequeue(out string waits)) { line.Start(waits); return; }
        line.End();
        if (line.Type == SystemTextController.Info && fieldWaits is { } name)
        {
            fieldWaits = null;
            lines[SystemTextController.FieldName].Start(name);
        }
    }

    /// <summary>The lines whose text may hold tags of its own; the others show what they are given, letter by letter.</summary>
    public static bool IsMarked(int type) => type is SystemTextController.Warning or SystemTextController.Info2 or SystemTextController.Gm
        or SystemTextController.GuildMegaphone or SystemTextController.AiWarning;

    // they take no mouse
    protected override void AddHits(AsGraphics g) { }
    public override object At(double x, double y) => null;
    public override AsTooltip TooltipOf(object hit) => null;
    public override RectD PlaceOf(object hit) => default;
}
