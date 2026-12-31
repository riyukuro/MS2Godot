using System.Globalization;
using Ms2.Avm2;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>What a scroll is used for: each has a movie of its own in the original, all of them the same window.</summary>
public enum ScrollKind { TakeBack, Enchant, Exchange, Upgrade, Extract, PetExtract, Remake, Repack, Socket, PetTraining }

/// <summary>How full the gauge under the item is, 0 to 1, and what stands on it.</summary>
public sealed record ScrollGauge(double Share, string Text);

/// <summary>What lies in one of the window's slots: the stage's name of the slot, the text the movie has under it.</summary>
public readonly record struct ScrollSlot(string Binding, string Name = "")
{
    /// <summary>The second text under it: the level its item is for.</summary>
    public string Level { get; init; } = "";
    /// <summary>The slot shows what an item is that nobody has yet; its name where a layout has room for it.</summary>
    public string Shows { get; init; }
}

/// <summary>How many the scroll is used for at once, and between what the player can choose.</summary>
public sealed record ScrollCount(int Value, int Least, int Most, bool Open);

/// <summary>A value of the item as it is and as it will be.</summary>
public readonly record struct ScrollChange(string Name, string Before, string After);

/// <summary>The values of the item in one text, under a line that says what they are; each can be kept as it is where <paramref name="Open"/>.</summary>
public sealed record ScrollValues(string Text, int Count, IReadOnlyList<int> Kept, bool Open)
{
    public bool Keeps(int row)
    {
        foreach (int kept in Kept) if (kept == row) return true;
        return false;
    }
    public bool Equals(ScrollValues o) => o != null && Text == o.Text && Count == o.Count && Open == o.Open && Kept.SequenceEqual(o.Kept);
    public override int GetHashCode() => HashCode.Combine(Text, Count, Open);
}

/// <summary>The values as they were and as they would be: the player takes one of them.</summary>
public sealed record ScrollChoice(string Before, int BeforeCount, string After, int AfterCount, int Chosen);

/// <summary>All a window shows, made anew by its controller whenever something changes.</summary>
public sealed record ScrollBoard
{
    public static readonly ScrollBoard Empty = new();
    /// <summary>Which of the plan's pages is out.</summary>
    public int Page { get; init; }
    public string Title { get; init; } = "";
    /// <summary>The item the scroll is used on, 0 for none, and its name in its colour.</summary>
    public long Item { get; init; }
    public string ItemName { get; init; } = "";
    /// <summary>The plan's slots in their order.</summary>
    public IReadOnlyList<ScrollSlot> Slots { get; init; } = [];
    /// <summary>The texts by the names of the movie's fields. A field without one keeps what its layout says.</summary>
    public IReadOnlyList<(string Field, string Text)> Texts { get; init; } = [];
    /// <summary>The text of <see cref="ScrollPlan.Grows"/>, also while it is not out: the window keeps the height it has from it.</summary>
    public string Longest { get; init; } = "";
    /// <summary>What the scroll changes of the item, a value each.</summary>
    public IReadOnlyList<ScrollChange> Changes { get; init; } = [];
    public ScrollValues Values { get; init; }
    public ScrollChoice Choice { get; init; }
    /// <summary>How many; null for a scroll that is used once.</summary>
    public ScrollCount Count { get; init; }
    /// <summary>The button's text and, where the scroll is not all it costs, the price on it.</summary>
    public string Label { get; init; } = "";
    public string Price { get; init; }
    /// <summary>How far the item would come; null without one.</summary>
    public ScrollGauge Gauge { get; init; }
    /// <summary>The price with its coin, for a button that has no place for it.</summary>
    public string Fee { get; init; }
    public bool On { get; init; }
    /// <summary>What was asked for has no answer yet: nothing in the window can be changed.</summary>
    public bool Waiting { get; init; }
    /// <summary>The slots of the bag's items the scroll can be used on, for a layout that has them inside the window.</summary>
    public IReadOnlyList<string> Choices { get; init; } = [];

    public string TextOf(string field)
    {
        foreach (var (name, text) in Texts) if (name == field) return text;
        return null;
    }
}

/// <summary>A scroll's window drawn without its movie: what its controller tells it.</summary>
public interface IScrollWindow
{
    /// <summary>Makes the window on its host's stage and gives the clip the dialog's placing, layer and drag work on.</summary>
    AsObject Open(UiHost host);
    /// <summary>The window covers the whole stage (a phone's).</summary>
    bool CoversStage => false;
    /// <summary>The bag's items are inside the window.</summary>
    bool ListsBag => false;
    void Show(ScrollBoard board);
    /// <summary>The key that closes windows: true when the window has taken it.</summary>
    bool StepBack() => false;
}

/// <summary>What the windows of all scrolls have in common when the engine draws them: what they show, their slots and their question.</summary>
public abstract class ScrollDialogController : UiController
{
    /// <summary>Where the window's parts are; null for one that only the movie shows.</summary>
    public abstract ScrollPlan Plan { get; }
    /// <summary>The window drawn by the engine; null while the movie shows it.</summary>
    public IScrollWindow Native { get; set; }
    public override bool CoversStage => Native is { CoversStage: true };
    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();

    /// <summary>A drawn window has no alignment() of its own: what shows of it stands in the middle. Its movie counts more
    /// than its picture (<see cref="ScrollPlan.High"/>).</summary>
    protected override bool AlignEntity(double stageW, double stageH)
    {
        if (Native == null || CoversStage) return base.AlignEntity(stageW, stageH);
        double taller = Native is ScrollWindow w ? w.Taller : 0;
        SetPositionInt((int)(stageW - Plan.Width) / 2, (int)(stageH - Plan.Height - taller) / 2);
        return true;
    }

    /// <summary>The window closes only to be opened again in another look.</summary>
    public bool Redrawn { get; set; }

    // ---- what the window asks for

    /// <summary>The large button.</summary>
    public abstract void Press();
    /// <summary>The button asks before it does anything, or what it does now costs nothing.</summary>
    public virtual bool AsksFirst => false;
    /// <summary>The player leaves the window.</summary>
    public virtual void Leave() => Close();
    /// <summary>An item of the bag is put in, or taken out again when it is in already.</summary>
    public abstract void Pick(long uid);
    /// <summary>The slot's item goes back into the bag.</summary>
    public abstract void TakeOut(string binding);
    /// <summary>How many are made at once.</summary>
    public virtual void SetCount(int count) { }
    /// <summary>A value is kept as it is, or no longer.</summary>
    public virtual void ToggleLock(int row) { }
    /// <summary>The values as they were, 0, or as they would be, 1, are the ones to take.</summary>
    public virtual void Choose(int set) { }
    /// <summary>The scroll can be used on the item.</summary>
    protected abstract bool Fits(Item item);
    /// <summary>The item stands before the others in the list of what can go in.</summary>
    protected virtual bool ListedFirst(Item item) => false;
    /// <summary>The bag's items of the tab the scroll's items are in.</summary>
    public Func<IEnumerable<Item>> BagItems = static () => [];

    // ---- what it shows

    /// <summary>What the window shows now; null while there is nothing to show.</summary>
    protected abstract ScrollBoard Board();

    /// <summary>Tells a drawn window what it shows.</summary>
    protected void Refresh()
    {
        if (Native == null || IsClosed || Host?.Entity == null || Board() is not { } board) return;
        choices.Clear();
        if (Native.ListsBag)
        {
            foreach (var item in BagItems()) if (ListedFirst(item)) choices[ChoiceSlot(item.Uid)] = item;
            foreach (var item in BagItems()) if (!ListedFirst(item) && Fits(item)) choices[ChoiceSlot(item.Uid)] = item;
        }
        Native.Show(board with { Choices = [.. choices.Keys] });
    }

    readonly Dictionary<string, Item> choices = new();
    string ChoiceSlot(long uid) => TypeName + "_Choice." + uid.ToString(CultureInfo.InvariantCulture);

    /// <summary>The item in one of the window's own slots, null for none.</summary>
    protected abstract Item ItemIn(string binding);
    /// <summary>What an item's slot and its tooltip show (ItemScrollSlot's flags, ASTooltip's).</summary>
    protected abstract (int Slot, int Tooltip) ItemFlags { get; }

    Item InSlot(string binding) => binding == null ? null : choices.TryGetValue(binding, out var item) ? item : ItemIn(binding);
    public long ItemAt(string binding) => InSlot(binding)?.Uid ?? 0;

    /// <summary>The members of a slot's object; false for an empty slot.</summary>
    public virtual bool SlotMembers(string binding, List<(string, object)> members) =>
        Model != null && InSlot(binding) is { } item
        && ItemSlot.Build(members, item, Model.HasLocalPlayer, choices.ContainsKey(binding) ? ItemFlags.Slot & ~WearerFlag : ItemFlags.Slot, Model, Model.ItemSlotSources);

    /// <summary>ASSlot's mark of gear the player cannot wear. In the phone's list it would say that the scroll cannot be used on it.</summary>
    const int WearerFlag = 4;

    /// <summary>What a slot says about its item, null for nothing.</summary>
    public virtual IDictionary<string, object> TipOf(string binding)
    {
        if (Model == null || InSlot(binding) is not { } item) return null;
        var tip = new ItemTooltip(Model, ItemFlags.Tooltip) { Localize = k => Host.Player.Translate?.Invoke(k) ?? k };
        return tip.Fill(item) ? tip.Data : null;
    }

    protected static string Money(long meso) => meso.ToString("N0", CultureInfo.InvariantCulture);

    // ---- the box of a question

    MessageBoxData question;
    /// <summary>A question of this window is on the screen, or waits behind another one: nothing is asked or sent beside it.</summary>
    public bool Asking => question != null && BoxShown(question);
    /// <summary>The item the open question is about; 0 for none.</summary>
    protected long AskedAbout => Asking ? question.ItemUid : 0;
    public Func<MessageBoxData, bool> BoxShown = MessageBoxQueue.Contains;
    /// <summary>Takes back the box of this window.</summary>
    public Action<MessageBoxData> CloseBox = MessageBoxQueue.Withdraw;

    protected void Ask(MessageBoxData box, Action<MessageBoxData> show)
    {
        question = box;
        show(box);
    }

    /// <summary>What a question was about has changed: its box goes, unanswered.</summary>
    protected void DropBox()
    {
        var box = question;
        question = null;
        if (box == null) return;
        box.Callback = static (_, _) => true;
        if (BoxShown(box)) CloseBox(box);
    }
}
