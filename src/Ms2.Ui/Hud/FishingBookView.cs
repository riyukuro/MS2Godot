namespace Ms2.Ui.Hud;

/// <summary>What of the fishing book is other than before.</summary>
[Flags]
public enum FishingChange { None = 0, Fisher = 1, List = 2, Detail = 4, All = -1 }

/// <summary>A fish of the book: whether it was ever caught, its rank, the best medal and whether it is new.</summary>
public sealed record BookFish(uint Id, string Icon, bool Known, int Rank, int Medal, bool New);

/// <summary>What the book tells about a fish; the counts only of a caught one.</summary>
public sealed record FishDetail(uint Id, string Icon, string Name, string Area, int Rank, string Grade, string About, bool Known, int Medal, string Total, string Big, string Best);

/// <summary>The fisher: the title with its sign, the grade of the mastery, how far it is and whether it is the last one, which has no end.</summary>
public sealed record Fisher(uint TitleId, string Title, string Grade, uint Now, uint Whole, bool Last = false)
{
    public double Part => Whole == 0 ? 0 : Math.Clamp((double)Now / Whole, 0, 1);
}

/// <summary>The fish of a habitat and what is known of the chosen one, for the window with a mouse and the page of the phone alike. The
/// window turns its pages; the phone's page shows the habitat as one list.</summary>
public sealed class FishingBookView : WindowView
{
    public const int Tabs = 4;
    static readonly string[] tabs = ["$s_fishingbook_water", "$s_fishingbook_seawater", "$s_fishingbook_etc", "$s_fishingbook_special"];
    public static string TabLabel(int tab) => tabs[tab];

    public Action<FishingChange> Moved = static _ => { };

    public Fisher Fisher { get; private set; } = new(0, "", "", 0, 0);
    public void SetFisher(Fisher fisher) { Fisher = fisher; Moved(FishingChange.Fisher); }

    /// <summary>Every fish of the habitat, in the book's order.</summary>
    public IReadOnlyList<BookFish> Fish { get; private set; } = [];
    public int Tab { get; private set; }
    public int Page { get; private set; }
    public int Pages => Math.Max(1, (Fish.Count + FishingBookController.PageSize - 1) / FishingBookController.PageSize);
    /// <summary>Whether a habitat has a new fish.</summary>
    public IReadOnlyList<bool> News { get; private set; } = new bool[Tabs];
    /// <summary>The place on the page that is lit.</summary>
    public int Place { get; private set; }
    public FishDetail Detail { get; private set; }

    /// <summary>The fish at a place of the page, null past the last one.</summary>
    public BookFish At(int place) => (uint)place < FishingBookController.PageSize && Page * FishingBookController.PageSize + place < Fish.Count ? Fish[Page * FishingBookController.PageSize + place] : null;

    public void SetFish(int tab, int page, IReadOnlyList<BookFish> fish, IReadOnlyList<bool> news)
    {
        bool other = Fish.Count > 0 && (tab != Tab || page != Page);
        (Tab, Page, Fish, News) = (tab, page, fish, news);
        if (other) Place = 0;
        Moved(FishingChange.List);
        // another page shows its first fish
        if (other && At(0) is { } first) Tell("onChangeFish", first.Id);
    }

    public void SetDetail(FishDetail detail) { Detail = detail; Moved(FishingChange.Detail); }

    public void PickTab(int tab) { if (tab != Tab && (uint)tab < Tabs) Tell("onTabChange", tab); }
    public void Turn(int by) => Tell(by < 0 ? "onPrevPage" : "onNextPage");
    public bool CanTurn(int by) => (uint)(Page + by) < (uint)Pages;

    public void PickPlace(int place)
    {
        if (At(place) is not { } fish || place == Place && Detail?.Id == fish.Id) return;
        Place = place;
        Moved(FishingChange.List);
        Tell("onChangeFish", fish.Id);
    }

    /// <summary>A fish of the whole list.</summary>
    public void PickFish(uint id) { if (Detail?.Id != id) Tell("onChangeFish", id); }

    /// <summary>Goes where a link in a text leads.</summary>
    public Action<string> Follow = static _ => { };
    /// <summary>How far the mastery is, in words.</summary>
    public Func<IDictionary<string, object>> GaugeTip = static () => null;
}
