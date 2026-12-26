using Ms2.Avm2;
using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>
/// What shows the system lines <see cref="SystemTextController"/> has ready: the movie (<see cref="MovieSystemLines"/>) or our own
/// (<see cref="NativeSystemText"/>). Each queues, plays and ends its lines by itself. The frames count from 1, where a line's clip
/// stands while it has nothing to show; a text starts it at 2.
/// </summary>
public interface ISystemLines
{
    /// <summary>The line of a message type (<see cref="SystemTextController.Warning"/> and so on) gets a text.</summary>
    void Say(int type, string text, int option = 0);
    /// <summary>The AI warning's time is over: the next one, or none.</summary>
    void EndAiWarning();
    /// <summary>The frame a type's line is at.</summary>
    int Frame(int type);
    /// <summary>The texts that wait behind the one a type's line shows.</summary>
    int Waiting(int type);
    /// <summary>A type's line goes on from this frame.</summary>
    void PlayFrom(int type, int frame);

    /// <summary>The warning that stands and the one that has rolled up, as last handed on.</summary>
    string WarningNow { get; }
    string WarningBefore { get; }
    /// <summary>The warnings roll one on.</summary>
    void RollWarnings();
    /// <summary>The standing warning in new words, from the start of its arrival; none above it.</summary>
    void RenewWarning(string text);
    /// <summary>The warnings that wait, which are given up.</summary>
    List<string> TakeWarnings();

    /// <summary>The quest lines stand still, so a text can come.</summary>
    bool QuestRolled { get; }
    /// <summary>The newest quest line that shows; one said while they roll waits behind it.</summary>
    string QuestNow { get; }
    /// <summary>The quest lines roll one on without a new one.</summary>
    void RollQuests();

    /// <summary>The clock of 800 ms the warnings and the quest lines roll on by.</summary>
    void StartClock();
    void StopClock();

    void ShowFieldName(bool on);
}

/// <summary>The lines of the movie: its own methods, and what it keeps of them.</summary>
sealed class MovieSystemLines : ISystemLines
{
    readonly UiHost host;
    readonly AsObject entity;
    readonly AsTimer timer;
    readonly AsMovieClip[] clips = new AsMovieClip[SystemTextController.AiWarning + 1];
    readonly AsArray[] queues = new AsArray[SystemTextController.AiWarning + 1];
    readonly int rolled, now, before;
    readonly MethodImpl roll;

    public MovieSystemLines(UiHost host)
    {
        this.host = host;
        entity = (AsObject)host.Entity;
        timer = Read(SlotOf("m_timer")) as AsTimer;
        void Of(int type, string clip, string queue = null)
        {
            clips[type] = host.Child(clip) as AsMovieClip;
            if (queue != null) queues[type] = Read(SlotOf(queue)) as AsArray;
        }
        Of(SystemTextController.Warning, "m_gameWarnMessage", "m_queueGameWarning");
        Of(SystemTextController.Warning2, "m_gameWarnMessage2", "m_queueGameWarning2");
        Of(SystemTextController.Info, "m_gameInfoMessage", "m_queueGameInfo");
        Of(SystemTextController.Info2, "m_gameInfoMessage2", "m_queueGameInfo2");
        Of(SystemTextController.Quest, "m_questMessage");
        Of(SystemTextController.Gm, "m_gmMessage");
        Of(SystemTextController.FieldName, "m_fieldMessage");
        Of(SystemTextController.Letter, "m_letterMessage", "m_queueLetter");
        Of(SystemTextController.Emergency, "m_emergency");
        Of(SystemTextController.Interact, "m_interactMessage");
        Of(SystemTextController.GuildMegaphone, "m_guildMegaphoneMessage", "m_queueGuildMegaphone");
        Of(SystemTextController.AiWarning, "m_aiWarningMessage", "m_queueAiWarningMessage");
        (rolled, now, before) = (SlotOf("m_rollingComplete"), SlotOf("m_strWarningStep1"), SlotOf("m_strWarningStep2"));
        roll = entity.Traits?.FindAny("onWarningTimer") is { Kind: BindingKind.Method } b ? b.Method : null;
    }

    int SlotOf(string name) => entity.Traits?.FindAny(name) is { Kind: BindingKind.Slot } b ? b.Slot : -1;

    object Read(int slot) => slot >= 0 && entity.Slots != null && slot < entity.Slots.Length ? entity.Slots[slot] : null;

    void Write(int slot, object value)
    {
        if (slot >= 0 && entity.Slots != null && slot < entity.Slots.Length) entity.Slots[slot] = value;
    }

    public void Say(int type, string text, int option = 0)
    {
        string method = type switch
        {
            SystemTextController.Info => "appendInfoMessage", SystemTextController.Info2 => "appendInfoMessage2",
            SystemTextController.Warning => "appendWarningMessage", SystemTextController.Warning2 => "appendWarningMessage2",
            SystemTextController.Quest => "appendQuestMessage", SystemTextController.Gm => "setGmMessage",
            SystemTextController.FieldName => "setFieldName", SystemTextController.Letter => "appendLetterMessage",
            SystemTextController.Emergency => "appendEmergencyMessage", SystemTextController.Interact => "appendInteractMessage",
            SystemTextController.GuildMegaphone => "appendGuildMegaphone", SystemTextController.AiWarning => "appendAiWarningMessage",
            _ => null,
        };
        if (method == null) return;
        if (type == SystemTextController.Emergency) host.Invoke(entity, method, text, option);
        else host.Invoke(entity, method, text);
    }

    public void EndAiWarning() => host.Invoke("onAiWarningMessage");

    public int Frame(int type) => clips[type] is { } c ? c.Frame + 1 : 1;
    public int Waiting(int type) => queues[type]?.Length ?? 0;
    public void PlayFrom(int type, int frame) { if (clips[type] is { } c) host.Invoke(c, "gotoAndPlay", frame); }

    string Text(int slot) => Read(slot) is { } s ? Rt.ToString(s) : "";
    public string WarningNow => Text(now);
    public string WarningBefore => Text(before);

    public void RollWarnings() => roll?.Invoke(entity, []);

    public void RenewWarning(string text)
    {
        if (clips[SystemTextController.Warning] is not { } clip) return;
        string plain = text;
        if (Field(clip, "step1") is { } first)
        {
            host.Set(first, "htmlText", text);
            if (first is AsTextField f) plain = f.Text ?? "";
        }
        if (Field(clip, "step2") is { } second) host.Set(second, "htmlText", "");
        Write(now, plain);
        Write(before, "");
        host.Invoke(clip, "gotoAndPlay", 2);
    }

    object Field(AsMovieClip clip, string step) => host.Child(step, clip) is AsDisplayObject at ? host.Child("textField", at) : null;

    public List<string> TakeWarnings()
    {
        var taken = new List<string>();
        if (queues[SystemTextController.Warning] is not { } queue) return taken;
        for (int i = 0; i < queue.Items.Count; i++) taken.Add(Rt.ToString(queue.Items[i]));
        queue.Items.Clear();
        return taken;
    }

    public bool QuestRolled => rolled >= 0 ? Rt.ToBoolean(Read(rolled)) : clips[SystemTextController.Quest] is not { Playing: true };
    public string QuestNow => clips[SystemTextController.Quest] is { } c && Field(c, "step1") is AsTextField f ? f.Text ?? "" : "";
    public void RollQuests() => host.Invoke(entity, "appendQuestMessage", "", true);

    public void StartClock() => timer?.start();
    public void StopClock() => timer?.stop();

    public void ShowFieldName(bool on) { if (clips[SystemTextController.FieldName] is { } c) host.Set(c, "visible", on); }
}
