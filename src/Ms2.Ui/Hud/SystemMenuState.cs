using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>The lines of the Esc menu, in the order they stand in.</summary>
public enum SystemMenuEntry { Leave, Channel, Graphic, Option, Character, Exit, Resume }

/// <summary>One channel of the list: how its row reads, and how it reads with how full it is.</summary>
public readonly record struct SystemMenuChannel(int Id, string Label, string Loaded);

/// <summary>What <see cref="SystemMenuController"/> tells an Esc menu that is drawn by the engine.</summary>
public interface ISystemMenuWindow
{
    AsObject Open(UiHost host);
    (double Width, double Height) CentredSize { get; }
    /// <summary>The menu fills the screen (a phone's page).</summary>
    bool CoversStage { get; }
    /// <summary>The way out of the field (null: this field has none), and whether the options have something new.</summary>
    void Show(string leaveText, bool redCircle);
    void SetChannels(IReadOnlyList<SystemMenuChannel> rows, int chosen, string prefix);
    /// <summary>The channel the player is on: a refused change goes back to it.</summary>
    void SetChannel(int id);
    /// <summary>Esc closes the innermost first: true when something inside the menu closed.</summary>
    bool StepBack();
}

/// <summary>What the Esc menu shows and what a press does, the same on a PC and on a phone.</summary>
public abstract class SystemMenuState : ISystemMenuWindow
{
    [Flags]
    public enum Dirty { None = 0, Panel = 1, Entries = 2, Channel = 4, List = 8, All = 15 }

    /// <summary>The list of channels lies over the lines below it: a second tap on a channel is not a press on the line under it.</summary>
    public const uint PickGraceMs = 450;
    /// <summary>One change of channel at a time: the next pick waits for the answer to this one, a refusal
    /// (<see cref="SetChannel"/>) or the field that unloads, and no longer than this when none comes.</summary>
    public const uint ChannelWaitMs = 3000;

    public Func<UiHost, AsObject> Opening = static _ => null;
    AsObject ISystemMenuWindow.Open(UiHost host) => Opening(host);
    public abstract (double Width, double Height) CentredSize { get; }
    public virtual bool CoversStage => false;
    protected abstract void Mark(Dirty what);
    public virtual bool StepBack() => false;

    public Action<SystemMenuEntry> EntryAsked = static _ => { };
    public Action<int> ChannelAsked = static _ => { };
    public Func<uint> Now = static () => (uint)Environment.TickCount;

    static readonly SystemMenuEntry[] Whole = Enum.GetValues<SystemMenuEntry>(), Short = Whole[1..];
    /// <summary>The way out of the field; null when it has none.</summary>
    public string LeaveText { get; private set; }
    public bool RedCircle { get; private set; }
    public IReadOnlyList<SystemMenuEntry> Entries => LeaveText == null ? Short : Whole;

    public IReadOnlyList<SystemMenuChannel> Channels { get; private set; } = [];
    /// <summary>The row of the player's channel, or of the one just asked for.</summary>
    public int Chosen { get; private set; }
    public string Prefix { get; private set; } = "";
    /// <summary>What stands in the closed box: the field's name for its channels, then the channel.</summary>
    public string ChannelText => (uint)Chosen < (uint)Channels.Count ? Prefix + Channels[Chosen].Loaded : "";

    public virtual void Show(string leaveText, bool redCircle)
    {
        (LeaveText, RedCircle) = (leaveText, redCircle);
        Mark(Dirty.All);
    }

    public virtual void SetChannels(IReadOnlyList<SystemMenuChannel> rows, int chosen, string prefix)
    {
        (Channels, Chosen, Prefix) = (rows, chosen, prefix ?? "");
        Mark(Dirty.Channel | Dirty.List);
    }

    public void SetChannel(int id)
    {
        askedAt = null;
        for (int i = 0; i < Channels.Count; i++)
            if (Channels[i].Id == id) { Choose(i); return; }
    }

    void Choose(int row)
    {
        if (row == Chosen) return;
        Chosen = row;
        Mark(Dirty.Channel | Dirty.List);
    }

    uint? pickedAt, askedAt;
    /// <summary>A channel was picked a moment ago: presses are the rest of a double tap.</summary>
    public bool Waits => pickedAt is { } at && Now() - at < PickGraceMs;

    /// <summary>A line pressed. The channel line only opens the choice; the menu that shows it does that.</summary>
    protected bool PickEntry(SystemMenuEntry entry)
    {
        if (Waits) return false;
        EntryAsked(entry);
        return true;
    }

    /// <summary>A channel pressed: asked for once, and not at all when the player is on it.</summary>
    protected void PickChannel(int row)
    {
        if (Waits || (uint)row >= (uint)Channels.Count || askedAt is { } at && Now() - at < ChannelWaitMs) return;
        pickedAt = Now();
        if (row == Chosen) return;
        askedAt = pickedAt;
        Choose(row);
        ChannelAsked(Channels[row].Id);
    }

    /// <summary>The menu's calls to its controller, by the names <see cref="SystemMenuController.OnCallback"/> knows.</summary>
    public static string CallOf(SystemMenuEntry entry) => entry switch
    {
        SystemMenuEntry.Graphic => "onGraphic",
        SystemMenuEntry.Option => "OnGameOptionDialog",
        SystemMenuEntry.Character => "OnSelectCharacter",
        SystemMenuEntry.Exit => "OnGameExit",
        SystemMenuEntry.Resume => "onCloseDialog",
        _ => null,
    };

    public static string LabelOf(SystemMenuEntry entry) => entry switch
    {
        SystemMenuEntry.Channel => "$s_systemmenu_channel",
        SystemMenuEntry.Graphic => "$s_systemmenu_graphic",
        SystemMenuEntry.Option => "$s_systemmenu_option",
        SystemMenuEntry.Character => "$s_systemmenu_character",
        SystemMenuEntry.Exit => "$s_systemmenu_exit",
        SystemMenuEntry.Resume => "$s_systemmenu_resume",
        _ => null,
    };
}
