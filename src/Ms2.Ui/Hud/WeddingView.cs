using Ms2.Ui.Items;
namespace Ms2.Ui.Hud;

public enum WeddingPage { Message, Mission, Skill }

/// <summary>What stands over the pages: whose wedding, since when, the picture's file and whether the partner asked for the divorce.</summary>
public sealed record WeddingHead(string Names, string Anniversary, string Days, string Picture, bool Divorce);
/// <summary>The intimacy inside its grade, with the original's texts for it.</summary>
public sealed record WeddingGauge(double Range, double Current, string Exp, string Grade)
{
    public double Part => Range > 0 ? Math.Clamp(Current / Range, 0, 1) : 0;
}
/// <summary>A couple mission: done by the couple (<paramref name="Satisfied"/>), its gifts taken (<paramref name="Taken"/>).</summary>
public sealed record WeddingMission(int Id, string Text, bool Satisfied, bool Taken, double Exp, ItemInfoSlot First, ItemInfoSlot Second);
/// <summary>A couple skill: a lasting one with what it gives now, or one that hands out an item.</summary>
public sealed record WeddingSkill(int Id, bool Item, bool Active, string Level, string Name, string Status, string Icon);

[Flags]
public enum WeddingChange { None, Head = 1, Tabs = 2, Notes = 4, Missions = 8, Skills = 16, Waits = 32, All = 63 }

/// <summary>
/// What the couple's window shows and reports, for every layout of it: the couple, the intimacy, the two notes, the missions and the
/// skills. The rules and the packets stay <see cref="WeddingDialogController"/>'s.
/// </summary>
public sealed class WeddingView : WindowView
{
    /// <summary>What the original's field takes for the own note.</summary>
    public const int NoteMax = 50;

    public Action<WeddingChange> Moved = static _ => { };
    public Action<int> TabPicked = static _ => { };
    public Action HistoryAsked = static () => { }, PictureAsked = static () => { }, DivorceAsked = static () => { };
    public Action<string> NoteAsked = static _ => { };
    public Action<int> GiftAsked = static _ => { }, SkillAsked = static _ => { };
    /// <summary>What was asked for and is not answered.</summary>
    public Func<bool> DivorceWaits = static () => false, NoteWaits = static () => false;
    public Func<int, bool> GiftWaits = static _ => false, SkillWaits = static _ => false;
    public Func<int, IDictionary<string, object>> ExpTip = static _ => null, SkillTip = static _ => null;

    public IReadOnlyList<string> Tabs { get; private set; } = ["", "", ""];
    public WeddingPage Tab { get; private set; }
    public WeddingHead Head { get; private set; } = new("", "", "", "", false);
    public WeddingGauge Love { get; private set; } = new(0, 0, "", "");
    public IReadOnlyList<WeddingMission> Missions { get; private set; } = [];
    public IReadOnlyList<WeddingSkill> Skills { get; private set; } = [];
    public string Theirs { get; private set; } = "";
    string stored = "", draft;
    /// <summary>The own note as it shows: after Save the words typed, until the server's or the next opening.</summary>
    public string Mine => draft ?? stored;
    public bool Writing { get; private set; }
    /// <summary>The words in the field while the own note is written.</summary>
    public string Words { get; private set; } = "";
    /// <summary>Counts the openings and the pages picked: the lists start at their top then.</summary>
    public int Turn { get; private set; }

    // ---- what the game says

    public void SetTabs(IReadOnlyList<string> tabs)
    {
        if (Tabs.SequenceEqual(tabs)) return;
        Tabs = tabs;
        Moved(WeddingChange.Tabs);
    }

    public void SetHead(WeddingHead head, WeddingGauge love)
    {
        if (Head == head && Love == love) return;
        (Head, Love) = (head, love);
        Moved(WeddingChange.Head);
    }

    public void SetPicture(string path) => SetHead(Head with { Picture = path ?? "" }, Love);

    /// <summary>The notes as the server has them. The own one is left alone while it is written.</summary>
    public void SetNotes(string theirs, string mine)
    {
        bool same = Theirs == theirs && stored == mine && (draft == null || Writing);
        (Theirs, stored) = (theirs, mine);
        if (!Writing) draft = null;
        if (!same) Moved(WeddingChange.Notes);
    }

    public void SetMissions(IReadOnlyList<WeddingMission> rows)
    {
        if (Missions.SequenceEqual(rows)) return;
        Missions = rows;
        Moved(WeddingChange.Missions);
    }

    public void SetSkills(IReadOnlyList<WeddingSkill> rows)
    {
        if (Skills.SequenceEqual(rows)) return;
        Skills = rows;
        Moved(WeddingChange.Skills);
    }

    /// <summary>The window opens on a tab, with nothing left of the last time.</summary>
    public void Begin(int tab)
    {
        Turn++;
        (Writing, draft, Words) = (false, null, "");
        Tab = (WeddingPage)Math.Clamp(tab, 0, 2);
        Moved(WeddingChange.All);
    }

    // ---- what is pressed

    public void Pick(int tab)
    {
        if ((uint)tab >= 3 || Tab == (WeddingPage)tab) return;
        // the original makes the page anew: what was typed and not sent is gone
        (Writing, draft, Words) = (false, null, "");
        Tab = (WeddingPage)tab;
        Turn++;
        TabPicked(tab);
        Moved(WeddingChange.All);
    }

    public bool CanWrite => !Writing && !NoteWaits();
    public void Write()
    {
        if (Tab != WeddingPage.Message || !CanWrite) return;
        Words = Mine;
        Writing = true;
        Moved(WeddingChange.Notes);
    }
    public void Type(string text) => Words = text ?? "";
    public void Drop()
    {
        if (!Writing) return;
        Writing = false;
        Moved(WeddingChange.Notes);
    }
    /// <summary>Ends the writing at once, as in the original; the question comes after.</summary>
    public void Save()
    {
        if (!Writing) return;
        Writing = false;
        draft = Words;
        Moved(WeddingChange.Notes);
        NoteAsked(draft);
    }

    public bool CanDivorce => Head.Divorce && !DivorceWaits();
    public void Divorce() { if (CanDivorce) DivorceAsked(); }

    public bool CanTake(int row) => (uint)row < (uint)Missions.Count && Missions[row] is { Satisfied: true, Taken: false } m && !GiftWaits(m.Id);
    /// <summary>The gift's own sound, on top of the button's click.</summary>
    public const string TakeSound = "System_MapleClick_01";
    public void Take(int row)
    {
        if (!CanTake(row)) return;
        UiSound.Play(TakeSound);
        GiftAsked(Missions[row].Id);
    }

    public bool CanReceive(int i) => (uint)i < (uint)Skills.Count && Skills[i] is { Item: true, Active: true } s && !SkillWaits(s.Id);
    public void Receive(int i) { if (CanReceive(i)) SkillAsked(Skills[i].Id); }

}
