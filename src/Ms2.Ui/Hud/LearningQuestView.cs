using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>What of the story quests is other than before.</summary>
[Flags]
public enum LearningChange { None = 0, Tree = 1, Page = 2, Start = 4, All = -1 }

public sealed record LearningNode(int Id, string Label);
/// <summary>A chapter: <see cref="Guide"/> is the learning quest its quests are taken by.</summary>
public sealed record LearningChapter(int Guide, string Label, bool IsNew, IReadOnlyList<LearningNode> Quests) { public bool Open { get; internal set; } }
/// <summary>A row of the tree: a chapter's, with <see cref="Quest"/> -1, or that of a quest of an open one.</summary>
public readonly record struct LearningRow(int Chapter, int Quest);

/// <summary>The learning quests by chapter as <see cref="LearningQuestController"/> gives them, and the page of the chosen one, for the window
/// with a mouse and the page of the phone alike.</summary>
public sealed class LearningQuestView : WindowView
{
    public Action<LearningChange> Moved = static _ => { };

    // ---- the tree

    public IReadOnlyList<LearningChapter> Chapters { get; private set; } = [];
    readonly List<LearningRow> rows = new();
    public IReadOnlyList<LearningRow> Rows => rows;
    /// <summary>The row that is lit, -1 for none.</summary>
    public int Row { get; private set; } = -1;
    public LearningChapter ChapterOf(int row) => Chapters[rows[row].Chapter];
    /// <summary>What a row is of: a quest's number, a chapter's below zero.</summary>
    public long IdOf(int row) => rows[row].Quest < 0 ? -1 - ChapterOf(row).Guide : ChapterOf(row).Quests[rows[row].Quest].Id;
    public string LabelOf(int row) => rows[row].Quest < 0 ? ChapterOf(row).Label : ChapterOf(row).Quests[rows[row].Quest].Label;

    /// <summary>The tree, with the row of quest <paramref name="quest"/> lit.</summary>
    public void SetTree(IReadOnlyList<LearningChapter> chapters, int quest)
    {
        Chapters = chapters;
        ListRows();
        Row = rows.FindIndex(r => r.Quest >= 0 && Chapters[r.Chapter].Quests[r.Quest].Id == quest);
        Moved(LearningChange.Tree);
    }

    void ListRows()
    {
        rows.Clear();
        for (int c = 0; c < Chapters.Count; c++)
        {
            rows.Add(new(c, -1));
            if (Chapters[c].Open) for (int q = 0; q < Chapters[c].Quests.Count; q++) rows.Add(new(c, q));
        }
    }

    /// <summary>A chapter opens or shuts, a quest is chosen.</summary>
    public void PickRow(int row)
    {
        if ((uint)row >= (uint)rows.Count) return;
        var (chapter, quest) = rows[row];
        if (quest < 0)
        {
            Chapters[chapter].Open = !Chapters[chapter].Open;
            ListRows();
            Row = rows.IndexOf(new(chapter, -1));
            Moved(LearningChange.Tree);
            return;
        }
        bool other = row != Row;
        Row = row;
        if (other) Moved(LearningChange.Tree);
        Tell("onSelectQuest", (uint)Chapters[chapter].Quests[quest].Id, Chapters[chapter].Guide);
    }

    // ---- the page

    public string Title { get; private set; } = "";
    /// <summary>The movie of the lesson, a file of the game's archive.</summary>
    public string Video { get; private set; } = "";
    public string Exp { get; private set; } = "";
    public string Meso { get; private set; } = "";
    public IReadOnlyList<ItemInfoSlot> Accept { get; private set; } = [];
    public IReadOnlyList<ItemInfoSlot> Complete { get; private set; } = [];
    public void SetRewards(IReadOnlyList<ItemInfoSlot> accept, IReadOnlyList<ItemInfoSlot> complete, string exp, string meso)
    {
        (Accept, Complete, Exp, Meso) = (accept, complete, exp, meso);
        Moved(LearningChange.Page);
    }
    public void SetTitle(string title) { if (title == Title) return; Title = title; Moved(LearningChange.Page); }
    public void SetVideo(string video) { if (video == Video) return; Video = video; Moved(LearningChange.Page); }

    /// <summary>The lesson can be begun: its quest is there to take, and no request for it is out.</summary>
    public bool CanStart => can && !Waits();
    /// <summary>It was asked to begin and the answer is not there yet.</summary>
    public bool IsOut => Waits();
    bool can;
    public Func<bool> Waits = static () => false;
    public void SetStart(bool can) { this.can = can; Moved(LearningChange.Start); }
    public void PickStart() { if (CanStart) Tell("onOk"); }
    public void Again() => Moved(LearningChange.Start);
}
