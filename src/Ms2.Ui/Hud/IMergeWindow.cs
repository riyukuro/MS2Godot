using System.Globalization;
using Ms2.Avm2;
using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>What the merge takes besides the item: its slot's name, its picture, and how much of it there is.</summary>
public readonly record struct MergeNeed(string Binding, string Icon, string Count);

/// <summary>All the merge window shows before a merge; made anew whenever a part of it changes.</summary>
public sealed record MergeBoard
{
    public static readonly MergeBoard Empty = new();
    /// <summary>The slots of the two lists.</summary>
    public IReadOnlyList<string> Items { get; init; } = [];
    public IReadOnlyList<string> Crystals { get; init; } = [];
    /// <summary>What is picked of them, 0 for nothing.</summary>
    public long Item { get; init; }
    public long Crystal { get; init; }
    /// <summary>The server has said which crystals the item takes; only then is it in its mould.</summary>
    public bool Known { get; init; }
    public string ItemIcon { get; init; } = "";
    public string ItemName { get; init; } = "";
    /// <summary>What the crystal takes with it, the crystal first; empty until the server has said it.</summary>
    public IReadOnlyList<MergeNeed> Needs { get; init; } = [];
    /// <summary>The values that can come of it.</summary>
    public string Title { get; init; } = "";
    public string Options { get; init; } = "";
    public string Price { get; init; } = "";
    /// <summary>The price and the rest are what the server said about this item with this crystal.</summary>
    public bool Priced { get; init; }
    /// <summary>A merge or a choice is sent, and only its answer lights the button again.</summary>
    public bool Waiting { get; init; }
}

/// <summary>What comes out: the item, and its new value, or the old one and the new one to choose from.</summary>
public sealed record MergeOutcome(string Icon, string Name, IReadOnlyList<string> Lines, string Old = null, string New = null)
{
    public bool Choice => New != null;
}

/// <summary>How an outcome is shown: after the film, as the result of a choice, or as it stands at the end.</summary>
public enum MergePlay { Film, Result, End }

/// <summary>The item merge window drawn without its movie: what its controller tells it.</summary>
public interface IMergeWindow
{
    /// <summary>Makes the window on its host's stage and gives the clip the dialog's placing, layer and drag work on.</summary>
    AsObject Open(UiHost host);
    /// <summary>The window covers the whole stage (a phone's).</summary>
    bool CoversStage => false;
    (double Width, double Height) Size { get; }
    /// <summary>How large it is drawn: smaller than the original's only where the stage is too small for it.</summary>
    double Fit => 1;
    void FitTo(double stageW, double stageH) { }
    void Show(MergeBoard board);
    void Play(MergeOutcome outcome, MergePlay how);
    /// <summary>Which of the two values is chosen, before it is sent.</summary>
    bool KeepNew { get; }
    void PickValue(bool keepNew);
    /// <summary>Back to the lists.</summary>
    void Reset();
    /// <summary>The film runs or its result is out: no slot says what it holds.</summary>
    bool Merging { get; }
    /// <summary>The key that closes windows: true when the window has taken it.</summary>
    bool StepBack() => false;
}

public sealed partial class ItemMergeOptionDialogController
{
    /// <summary>The window drawn by the engine; null while the movie shows it.</summary>
    public IMergeWindow Native { get; set; }
    public override bool CoversStage => Native is { CoversStage: true };

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();

    /// <summary>Where the drawn window stands: by the talk window as the movie does, a little smaller where it would leave the stage.</summary>
    void LayoutNative(double stageW, double stageH)
    {
        if (CoversStage) return;
        Native.FitTo(stageW, stageH);
        double fit = Native.Fit, h = Native.Size.Height;
        double x = (stageW - Native.Size.Width * fit) / 2, y = 0;
        if (TalkWindow() is { } talk)
        {
            (x, y) = (talk.IllustX - 80, talk.LowerCutY + 12);
            if (x == -1 || y == -1) return;
            // the movie, too, is made smaller until its top is on the stage
            if (y - h * fit < 0) Native.FitTo(stageW, Math.Max(1, y));
            y -= h * Native.Fit;
        }
        Host.Set(Host.Entity, "x", x);
        Host.Set(Host.Entity, "y", y);
        KeepWholeOnStage(stageW, stageH);
    }

    // ---- which answer belongs to what

    /// <summary>The answers name no item. They come in the order of the requests, so counting them tells which one the last pick waits for:
    /// selections and previews that are not answered, and how many of the previews were asked for after the last selection.</summary>
    int selectionsOut, previewsOut, previewsSince;
    /// <summary>The materials of the picked item are in.</summary>
    bool known;
    /// <summary>The item and the crystal the last preview was about. A merge at the price of another crystal is never sent.</summary>
    (long Item, long Crystal) priced;
    public bool Priced => MaterialUid != 0 && priced == (ItemUid, MaterialUid);

    public Func<long> Clock { get; set; } = () => Environment.TickCount64;
    /// <summary>What is not answered after so long never is: a server says nothing to a pick that has left the bag meanwhile.</summary>
    public const int UnansweredMs = 10_000;
    long pickedAt, sentAt;
    bool PickLost => Clock() - pickedAt >= UnansweredMs;

    void SelectionSent()
    {
        if (PickLost) selectionsOut = previewsOut = 0;
        pickedAt = Clock();
        selectionsOut++;
        previewsSince = 0;
        MaterialUid = 0;
        known = false;
    }

    void PreviewSent()
    {
        if (PickLost) selectionsOut = previewsOut = previewsSince = 0;
        pickedAt = Clock();
        previewsOut++;
        previewsSince++;
    }

    /// <summary>A list of materials; false for one of an item picked before.</summary>
    bool SelectionAnswered()
    {
        if (selectionsOut > 0 && --selectionsOut > 0) return false;
        // whatever was asked before that selection is answered by now, or never
        previewsOut = Math.Min(previewsOut, previewsSince);
        known = true;
        return true;
    }

    /// <summary>A preview; false for one of a crystal picked before.</summary>
    bool PreviewAnswered()
    {
        bool asked = previewsOut > 0;
        if (asked && (--previewsOut > 0 || MaterialUid == 0)) return false;
        priced = (ItemUid, MaterialUid);
        return true;
    }

    /// <summary>A merge is sent and not answered.</summary>
    public bool MergeOut => mergeSent;
    /// <summary>The old value and the new one are out, and which of them stays is not said yet, or not answered.</summary>
    public bool Choosing { get; private set; }
    bool choiceSent;
    /// <summary>Something is sent that only its answer ends.</summary>
    public bool InFlight => mergeSent || choiceSent;
    /// <summary>The take-back of a merge waits for its answer: its refusal would look like this window's.</summary>
    public Func<bool> OtherInFlight = static () => false;

    /// <summary>Which value stays; said once.</summary>
    public void Choose(bool keepNew)
    {
        if (closing || !Choosing || choiceSent) return;
        (choiceSent, sentAt) = (true, Clock());
        Send(ItemMergeRequest.ChoiceOf((byte)(keepNew ? 1 : 0)));
        Refresh();
    }

    // ---- another look of the window takes over

    /// <summary>What another look of the window goes on with. Nothing is sent again.</summary>
    public sealed record Held(int Phase, long Item, long Crystal, bool Special, IReadOnlyList<long> Materials, MergeOptionProxy Proxy, bool Known, (long, long) Priced,
        int SelectionsOut, int PreviewsOut, int PreviewsSince, bool MergeSent, bool Asked, (int Normal, int Special, int Value)? Choice, bool ChoiceSent,
        long Result, bool Talked, long First, bool KeepNew);

    /// <summary>What to hand to the window that takes this one's place.</summary>
    public Held Unanswered => new(Phase, ItemUid, MaterialUid, Special, materials.ToArray(), Proxy, known, priced, selectionsOut, previewsOut, previewsSince,
        mergeSent, Asking, Choosing ? lastChoice : null, choiceSent, Phase == 6 ? resultUid : 0, talked, FirstItem, Choosing && ChosenNew);

    /// <summary>What the window goes on with when it is opened once more in another look.</summary>
    public Held TakeOver { get; init; }

    /// <summary>The window is closed only to be drawn another way.</summary>
    public bool Redrawn { get; set; }

    /// <summary>The new one of the two values is marked in the window that is open.</summary>
    bool ChosenNew
    {
        get => Native != null ? Native.KeepNew : NewValue is { } radio && Rt.ToBoolean(Host.Get(radio, "selected"));
        set
        {
            if (Native != null) Native.PickValue(value);
            else if (value && NewValue is { } radio) Host.Set(radio, "selected", true);
        }
    }
    object NewValue => Host?.Entity != null && Host.Child("m_mold") is { } mold && Host.Child("fusionOptionSelect", mold) is { } two ? Host.Child("newOption", two) : null;

    (int Normal, int Special, int Value) lastChoice;
    long resultUid;
    bool talked;        // the result's talk was asked for

    void Resume(Held held)
    {
        (Phase, ItemUid, MaterialUid, Special, Proxy, FirstItem) = (held.Phase, held.Item, held.Crystal, held.Special, held.Proxy, held.First);
        (known, priced, selectionsOut, previewsOut, previewsSince) = (held.Known, held.Priced, held.SelectionsOut, held.PreviewsOut, held.PreviewsSince);
        (mergeSent, talked) = (held.MergeSent, held.Talked);
        pickedAt = sentAt = Clock();
        materials.AddRange(held.Materials);
        RefreshMaterialBag();
        if (known) ShowPicked();
        if (known && Priced && Find(ItemUid) != null) ShowOffer();
        Refresh();
        if (held.Choice is { } choice)
        {
            ShowChoice(choice.Normal, choice.Special, choice.Value, MergePlay.End);
            ChosenNew = held.KeepNew;            // while it can still be chosen
            choiceSent = held.ChoiceSent;
            Phase = held.Phase;
            Refresh();
        }
        else if (held.Result != 0 && Find(held.Result) is { } item) ShowResult(item, MergePlay.End);
        else if (held.Asked)
        {
            Phase = 3;
            ClickMerge();
        }
        PickFirst();
    }

    /// <summary>The result is on the screen: the talk it goes on with is asked for, once for each.</summary>
    public void OutcomeShown()
    {
        if (talked || closing) return;
        talked = true;
        Send(ResultTalk());
    }

    // ---- the box of the question

    /// <summary>The question before a merge is on the screen: nothing else asks or merges beside it.</summary>
    public bool Asking => question != null && BoxShown(question);
    /// <summary>The box is on the screen, or waits behind another one.</summary>
    public Func<MessageBoxData, bool> BoxShown = MessageBoxQueue.Contains;
    /// <summary>Takes back the box of this window.</summary>
    public Action<MessageBoxData> CloseBox = MessageBoxQueue.Withdraw;

    void DropBox()
    {
        var box = question;
        question = null;
        if (box != null && BoxShown(box)) CloseBox(box);
    }

    // ---- the bag changes

    /// <summary>The bag or what is worn has changed: an item that is gone, or can no longer be merged, leaves the window. While a merge waits
    /// or its result is out nothing moves; the lists are made anew afterwards.</summary>
    public void BagChanged()
    {
        // the movie's own lists stay as they are until the next pick; its button finds out by itself
        if (Native == null || closing || IsClosed || Phase == 0 || InFlight || Choosing || Phase == 6) return;
        if (ItemUid != 0 && !Fusionable(Find(ItemUid)))
        {
            DropBox();
            Forget();
            SetPhase(1);
        }
        else if (MaterialUid != 0 && (FindBag ?? Find)(MaterialUid) == null)
        {
            DropBox();
            MaterialUid = 0;
            SetPhase(2);
        }
        ResetMergeItems();
        RefreshMaterialBag();
        Refresh();
        PickFirst();
    }

    void Forget()
    {
        (ItemUid, MaterialUid, Special, known, priced) = (0, 0, false, false, default);
        materials.Clear();
    }

    // ---- what a drawn window shows and asks

    /// <summary>The names of the slots that are in none of the two lists.</summary>
    public string PickedSlot => TypeName + "_Picked";
    string NeedSlot(int i) => TypeName + "_Need." + i.ToString(CultureInfo.InvariantCulture);

    void Refresh()
    {
        if (Native == null || closing) return;
        var item = Find(ItemUid);
        Native.Show(new MergeBoard
        {
            Items = [.. GetBagSlotBindings(MergeBag)],
            Crystals = known ? [.. GetBagSlotBindings(MaterialBag)] : [],
            Item = ItemUid, Crystal = MaterialUid, Known = known && item != null, ItemIcon = item?.IconPath ?? "", ItemName = item != null ? ColoredName(item) : "",
            Needs = Priced ? Needs() : [],
            Title = OptionTitle, Options = Priced ? PreviewText() : "",
            Price = PriceText(Priced ? Proxy.Meso : 0), Priced = Priced, Waiting = InFlight,
        });
    }

    string OptionTitle => IsGms2 ? ClientFormat.Format(T("s_item_merge_option_grade_current"), Proxy.Step > 0 ? Proxy.Step : 1) : T("s_item_merge_option_grade_current");

    IReadOnlyList<MergeNeed> Needs()
    {
        var needs = new List<MergeNeed> { new(PickedCrystal, (FindBag ?? Find)(MaterialUid)?.IconPath ?? "", "") };
        for (int i = 0; i < Proxy.Ingredients.Length; i++)
            if (NeedOf(Proxy.Ingredients[i]) is { } n) needs.Add(new(NeedSlot(i), n.Icon, n.Text));
        return needs;
    }

    public string PickedCrystal => TypeName + "_Crystal";

    /// <summary>The item of a slot, 0 for none: only the two lists' slots have one to pick.</summary>
    public long ItemAt(string name) => name != null && ParseSlot(name, out var list, out int i) ? list[i].Uid : 0;

    /// <summary>The item in a slot of the lists has a merged value already.</summary>
    public bool MergedAt(string name) => name != null && ParseSlot(name, out var list, out int i) && HasMergedOptions(list[i]);

    /// <summary>The members of a slot's object; false for an empty slot.</summary>
    public bool SlotMembers(string name, List<(string, object)> members)
    {
        if (Model is not { HasLocalPlayer: true }) return false;
        var item = ParseSlot(name ?? "", out var list, out int i) ? list[i] : name == PickedSlot ? Find(ItemUid) : name == PickedCrystal ? Find(MaterialUid) : null;
        if (item != null) return ItemSlot.Build(members, item, true, SlotFlags, Model, Model.ItemSlotSources);
        return IngredientOf(name) is { } need && ItemSlot.BuildById(members, need, RankOfId(need), 0, Model, Model.ItemSlotSources);
    }

    /// <summary>The item of an ingredient's slot, null for another slot.</summary>
    int? IngredientOf(string name)
    {
        for (int i = 0; i < Proxy.Ingredients.Length; i++) if (name == NeedSlot(i)) return NeedOf(Proxy.Ingredients[i])?.Item;
        return null;
    }

    /// <summary>What a slot of the drawn window says about its item, null for nothing. As in the movie none does during a merge.</summary>
    public IDictionary<string, object> TipOf(string name)
    {
        if (name == null || Native is { Merging: true }) return null;
        if (ParseSlot(name, out _, out _)) return GetSlotTooltip(name);
        if (name == PickedSlot) return TooltipOf(Find(ItemUid));
        if (name == PickedCrystal) return TooltipOf(Find(MaterialUid));
        return IngredientOf(name) is { } need ? ItemTooltip.ById(Model, TooltipFlags, need, RankOfId(need)) : null;
    }

    IDictionary<string, object> TooltipOf(Item item)
    {
        var tip = new ItemTooltip(Model, TooltipFlags) { Localize = k => Host.Player.Translate?.Invoke(k) ?? k };
        return item != null && tip.Fill(item) ? tip.Data : null;
    }

    /// <summary>A click on an item, or on a crystal, of the lists.</summary>
    public void PickItem(long uid)
    {
        if (InFlight || Choosing || Asking || Phase is 0 or 6 || uid == ItemUid && (known || !PickLost) || mergeItems.FindIndex(i => i.Uid == uid) < 0) return;
        SelectItem(uid);
    }

    public void PickCrystal(long uid)
    {
        if (InFlight || Choosing || Asking || Phase is 0 or 6 || !known || uid == MaterialUid && (Priced || !PickLost) || materialItems.FindIndex(i => i.Uid == uid) < 0) return;
        SelectMaterial(uid);
    }

    /// <summary>A press on the button merges at once, without a question: what is picked has no merged value yet and nothing is missing.</summary>
    public bool MergesUnasked => CheckMerge() == CheckOk && !HasMergedOptions(Find(ItemUid));

    /// <summary>On from the result: the same item once more, as in the original, unless another one was asked for meanwhile.</summary>
    public void LeaveResult()
    {
        if (Phase != 6 || InFlight) return;
        long same = ItemUid;
        ResetDialog();
        if (Phase == 1 && mergeItems.Exists(i => i.Uid == same)) SelectItem(same);
    }
}
