namespace Ms2.Ui.Hud;

/// <summary>What of the emotes changed for the window that shows them.</summary>
[Flags]
public enum EmoteChange { None = 0, List = 1, Keys = 2, Search = 4 }

/// <summary>An emote the player has. <see cref="Key"/> is the name of the key it is on, empty for none.</summary>
public sealed record Emote(uint Id, string Key, string Icon, bool IsNew, bool Locked, bool Favorite);

/// <summary>
/// The emotes as their window holds them, those the player does alone and those for two: the list in its order, what it is filtered by,
/// which emote waits for a key, and what a press reports. Which emotes are in it is the controller's.
/// </summary>
public sealed class EmoteView(bool couple, bool gms2) : WindowView
{
    public const int SearchChars = 40;

    public Action<EmoteChange> Moved = static _ => { };
    /// <summary>The emotes for two, which have no keys.</summary>
    public bool Couple { get; } = couple;
    /// <summary>The global client's window: narrower, and without the search, the favourites and the order.</summary>
    public bool Gms2 { get; } = gms2;
    public bool HasKeys => !Couple;
    public bool HasTools => !Gms2;
    public int Columns => Gms2 ? DynamicActionDialogController.Gms2GridColumns : DynamicActionDialogController.GridColumns;
    int Least => Couple ? Gms2 ? CoupleActionDialogController.Gms2GridMinimum : CoupleActionDialogController.GridMinimum
        : Gms2 ? DynamicActionDialogController.Gms2GridMinimum : DynamicActionDialogController.GridMinimum;

    public IReadOnlyList<Emote> Emotes { get; private set; } = [];
    /// <summary>The rows of the grid, the empty places at its end with them.</summary>
    public int Rows => (Math.Max(Emotes.Count, Least) + Columns - 1) / Columns;
    /// <summary>The emote that was learnt last and not seen yet: the list shows it when it is filled.</summary>
    public uint Newest { get; private set; }
    public void SetEmotes(IReadOnlyList<Emote> emotes, uint newest)
    {
        (Emotes, Newest) = (emotes, newest);
        Moved(EmoteChange.List | EmoteChange.Keys);
    }
    public int IndexOf(uint id)
    {
        for (int i = 0; i < Emotes.Count; i++) if (Emotes[i].Id == id) return i;
        return -1;
    }
    public Emote Find(uint id) => IndexOf(id) is >= 0 and var i ? Emotes[i] : null;

    // ---- the names

    public Func<uint, string> NameOf = static _ => "";
    /// <summary>The words that do the emote when they are written in the chat.</summary>
    public Func<uint, string> WordsOf = static _ => "";
    public Func<uint, IDictionary<string, object>> Tip = static _ => null;
    public const string KeyHint = "$s_dynamic_input_tooltip";

    // ---- the order and the favourites

    public bool FavoriteOnly { get; private set; }
    /// <summary>The newest first.</summary>
    public bool Descending { get; private set; }
    /// <summary>What the controller filters by, for a window that takes the place of an open one.</summary>
    public void SetFilter(bool favoriteOnly, bool descending, string search)
    {
        (FavoriteOnly, Descending, Sought, before) = (favoriteOnly, descending, search, search);
        Line?.SetText(before);
        Moved(EmoteChange.List | EmoteChange.Search);
    }
    public void PickFavoriteOnly()
    {
        FavoriteOnly = !FavoriteOnly;
        Moved(EmoteChange.List);
        Tell("onFavoriteSort", FavoriteOnly);
    }
    public void PickOrder()
    {
        Descending = !Descending;
        Moved(EmoteChange.List);
        Tell("onSort", Descending);
    }
    public void PickFavorite(uint id)
    {
        if (IndexOf(id) is not (>= 0 and var i)) return;
        var list = new List<Emote>(Emotes);
        list[i] = list[i] with { Favorite = !list[i].Favorite };
        Emotes = list;
        Moved(EmoteChange.List);
        Tell("onFavorite", id, list[i].Favorite);
    }

    // ---- what is done with one

    public void Use(uint id) => Tell("onSelectEmotion", id);
    /// <summary>Shows the emote on a figure instead.</summary>
    public void Preview(uint id) => Tell("onShiftRClick", id);

    /// <summary>The emote whose key the next press on the keyboard is, 0 for none.</summary>
    public uint Waiting { get; private set; }
    public void SetWaiting(uint id)
    {
        if (id == Waiting) return;
        Waiting = id;
        Moved(EmoteChange.Keys);
    }
    public void WaitForKey(uint id) { if (HasKeys && id != Waiting) Tell("onFocusIn", id); }
    public void EndWait() { if (Waiting != 0) Tell("onFocusOut"); }

    // ---- the search

    /// <summary>The line it is written in, once the window has one.</summary>
    public ITextLine Line { get; private set; }
    string before = "";
    public string Search => Line?.Text ?? before;
    /// <summary>The text the list was filled for.</summary>
    public string Sought { get; private set; } = "";
    public void TakeLine(ITextLine line) { Line = line; line.SetText(before); }
    public void PickSearch()
    {
        if (Search == Sought) return;
        Sought = Search;
        Tell("onSearch", Sought);
        Moved(EmoteChange.Search);
    }
    public void ClearSearch()
    {
        before = "";
        Line?.SetText("");
        PickSearch();
        Moved(EmoteChange.Search);
    }
    /// <summary>Enter in the line: it is sought, and the keys are the game's again.</summary>
    public bool EnterSearch()
    {
        if (Line is not { Focused: true }) return false;
        PickSearch();
        Line.Focus(false);
        return true;
    }
}
