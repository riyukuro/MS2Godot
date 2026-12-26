using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

// The fusion that is paid for, what the page keeps of a changed bag, and what a drawn window shows of it.
public sealed partial class LapenshardUpgradeTabPage
{
    /// <summary>A fusion the server has not answered yet.</summary>
    sealed record Fusion(long Uid, int ItemId, int Slot)
    {
        /// <summary>The answer is this fusion's. A server names a lapenshard of the bag by its uid or, since that one is gone by then,
        /// by 0; a worn one by its slot.</summary>
        public bool Fits(LapenshardMessage.UpgradeResult r) =>
            r.ItemId == ItemId && (Uid != 0 ? r.Uid == 0 || r.Uid == Uid : r.Uid == 0 && (r.Slot == Slot || r.Slot == 0));
    }

    Fusion asked;
    /// <summary>The row what is shown was read from: it changes when the server's own numbers come.</summary>
    LapenshardTable.Row offer;
    bool rated;

    /// <summary>A fusion is paid for and not answered.</summary>
    public bool Pays => State == StateRequested;

    /// <summary>What the page shows beside its lists.</summary>
    public LapenBoard Board { get; private set; } = LapenBoard.Empty;

    // ---- the fusion

    /// <summary>What is sent is what is shown. When an offer began or ended, or the server's numbers came meanwhile, the page shows
    /// the new ones and this press pays nothing.</summary>
    bool OfferStands()
    {
        if (panelSource == null || SaleRate() == SaleRateRead && Equals(offer, Owner.Model.Tables.Lapenshards.Get(Source.ItemId))) return true;
        OfferChanged();
        return false;
    }

    /// <summary>What the fusion takes is read again.</summary>
    internal void OfferChanged()
    {
        if (root == null || State != StateSelect) return;
        BuildSlotPanel();
        UpdateIngredientCount();
    }

    /// <summary>No answer came: the server refused without a word and took nothing. The page asks again.</summary>
    void Refused(Fusion which)
    {
        if (!ReferenceEquals(asked, which) || State != StateRequested) return;
        asked = null;
        State = StateSelect;
        if (root != null) ShowAgain();
    }

    /// <summary>From a result back to the empty page. Not while the answer is out: the fusion is paid for already.</summary>
    void StartOver()
    {
        if (Pays) return;
        Owner.DropQuestion();
        ResetState();
        Notify(8);
    }

    /// <summary>The answer came while the other page was shown.</summary>
    void EndUnseen(bool success)
    {
        if (Drawn != null) Ended(success); else ClearSource();
        ClearIngredients();
        State = StateDone;
    }

    /// <summary>The board of a result, and the lapenshard leaves the page.</summary>
    void Ended(bool success)
    {
        var m = Owner.Model;
        var source = panelSource ?? Source;
        int next = m.Tables.Lapenshards.Get(source.ItemId)?.Next ?? 0, id = success && next != 0 ? next : source.ItemId;
        var item = Item.Create(m.Tables.Items, id, Rank(id));
        SetInfoSlot(SuccessSlot, item);
        SetInfoSlot(FailSlot, Item.Create(m.Tables.Items, source.ItemId, Rank(source.ItemId)));
        Board = new LapenBoard
        {
            Moment = success ? LapenMoment.Success : LapenMoment.Fail, Key = LapenshardSystemController.KeyOf(source), Binding = SuccessSlot,
            Name = item == null ? "" : RankColored(id, item.Rarity), Before = FailSlot, BeforeName = RankColored(source.ItemId, Rank(source.ItemId)),
            Last = success && !m.Tables.Lapenshards.HasUpgrade(id),
        };
        panelSource = null;
        ClearSource();
    }

    // ---- the page as it stands

    /// <summary>The page comes up with what is in it: for the first time, after the other page, or drawn another way.</summary>
    void ShowAgain()
    {
        // the movie plays its result once and leaves none for a drawn window
        if (State is StateResult or StateDone && (Drawn == null || Board.Moment is not (LapenMoment.Success or LapenMoment.Fail))) ResetState();
        if (State is StateResult) State = StateDone;
        Refresh();
        if (Pays && Drawn == null && host != null && host.Get(root, "m_body") != null)
        {
            // the movie builds its panel for a lapenshard put in, then waits as after the press
            State = StateSelect;
            BuildSlotPanel();
            State = StateRequested;
            host.Invoke(root, "RequestUpgrade");
        }
    }

    internal override void BagChanged(bool shard)
    {
        if (root == null || Drawn == null) return;
        if (State is StateRequested or StateResult) return;      // the answer comes first, and the film before its lists
        if (shard) Refresh(); else SetBoard(false);
    }

    /// <summary>The lists as the bag is now. What was put in stays as long as it is there: a lapenshard sold, moved or used up leaves
    /// the page, and so does what was to go into it when it is gone, locked or too few by now.</summary>
    void Refresh()
    {
        var given = ingredients.ToArray();
        int before = IngredientTotal;
        if (State == StateSelect || Pays)
        {
            BuildSourceBag();
            var (key, held) = (LapenshardSystemController.KeyOf(Source), Source);
            if (!Pays && host != null && HasPlayer && (Source = sourceItems.Find(i => LapenshardSystemController.KeyOf(i) == key)) == null)
            {
                Owner.DropQuestion();
                ResetState();
            }
            else Source ??= held;
        }
        else BuildSourceBag();
        BuildIngredientBag();                                    // empties what was given
        foreach (var (uid, count) in given)
        {
            int i = Source == null ? -1 : ingredientItems.FindIndex(it => it.Uid == uid);
            if (i < 0 || ingredientItems[i].Count < count) { if (!Pays) continue; }
            ingredients[uid] = count;
            IngredientTotal += count;
            if (i >= 0) MarkIngredient(i, -count);
        }
        BuildSlotPanel();
        UpdateIngredientCount();
        if (State == StateSelect && IngredientTotal != before) SendMode4();
    }

    // ---- a drawn window

    void SetBoard(bool film)
    {
        if (Drawn is not { } drawn) return;
        if (State is not (StateResult or StateDone)) Board = ReadBoard();
        drawn.Show(Board, film);
    }

    LapenBoard ReadBoard()
    {
        if (panelSource == null || offer == null) return LapenBoard.Empty;
        var lines = new BoardLine[slotItems.Count];
        for (int i = 0; i < lines.Length; i++) lines[i] = new BoardLine(Idx(SlotBag, i), LineCount(i, IngredientTotal));
        var next = offer.Next;
        return new LapenBoard
        {
            Moment = LapenMoment.Chosen, Key = LapenshardSystemController.KeyOf(panelSource), Binding = SourceSlot, Name = RankColored(panelSource.ItemId, Rank(panelSource.ItemId)),
            NextBinding = next != 0 ? ResultSlot : "", NextName = next != 0 ? RankColored(next, Rank(next)) : "", Lines = lines,
            Chance = rated ? ClientFormat.Format(Owner.Model.Tables.Common("s_lapenshard_tabname_upgrade_success_prob"), SuccessRate / 100f) : "",
            Fee = offer.Meso > 0 ? MoneyText(offer.Meso) : "",
        };
    }

    internal override LapenList List(int list) => list switch
    {
        0 => new(SourceBag, sourceItems.Count, State is StateSelect or StateRequested ? IndexOf(LapenshardSystemController.KeyOf(Source)) : -1, Array.Empty<int>()),
        1 => new(IngredientBag, ingredientItems.Count, -1, Given()),
        _ => default,
    };

    int IndexOf(long key) => sourceItems.FindIndex(i => LapenshardSystemController.KeyOf(i) == key);

    List<int> Given()
    {
        var at = new List<int>();
        for (int i = 0; i < ingredientItems.Count; i++) if (ingredientItems[i].HasFlags(2)) at.Add(i);
        return at;
    }

    /// <summary>A click in a list. From a result the next lapenshard can be put in at once.</summary>
    internal void Choose(int list, long key)
    {
        if (root == null || !HasPlayer || key == 0 || State is StateRequested or StateResult) return;
        if (list == 1)
        {
            if (State == StateSelect) SelectIngredientItem(ingredientItems.FindIndex(i => i.Uid == key));
            return;
        }
        int at = IndexOf(key);
        if (at < 0 || State == StateSelect && LapenshardSystemController.KeyOf(Source) == key) return;
        SendMode3(sourceItems[at]);
    }

    internal void PressButton()
    {
        if (root == null || !HasPlayer) return;
        if (State == StateDone) StartOver();
        else if (State == StateSelect && Owner.CanUse()) SendMode5();
    }

    internal void FilmDone()
    {
        if (root == null || State != StateResult) return;
        State = StateDone;
        Notify(0xc);
    }
}
