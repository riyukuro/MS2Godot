namespace Ms2.Ui.Shop;

/// <summary>A picture that turns on the home of the older layout.</summary>
public sealed record MarketBannerPicture(string Name) { public string Picture { get; set; } = ""; }

/// <summary>What a tab of the Meret Market shows. It stays while another tab is open.</summary>
public sealed class MarketPage(int tab, MarketPageKind kind)
{
    public int Tab { get; } = tab;
    public MarketPageKind Kind { get; } = kind;

    // ---- the categories

    public IReadOnlyList<MarketCategory> Categories { get; private set; } = [];
    public int Category { get; private set; } = -1;
    public int CategoryId => (uint)Category < (uint)Categories.Count ? Categories[Category].Id : 0;
    readonly HashSet<int> open = new();
    readonly List<int> rows = new();
    /// <summary>The categories that show, by their number.</summary>
    public IReadOnlyList<int> ShownCategories => rows;

    internal void SetCategories(List<MarketCategory> list)
    {
        for (int i = 0; i < list.Count; i++)
        {
            for (int up = i - 1; up >= 0 && list[i].Upper < 0; up--) if (list[up].Depth < list[i].Depth) list[i].Upper = up;
            if (list[i].Upper is >= 0 and var u) list[u].HasLower = true;
        }
        (Categories, Category) = (list, -1);
        open.Clear();
        Unfold();
    }

    internal void Choose(int row)
    {
        Category = row;
        // only the way to the chosen row stays open
        open.Clear();
        for (int i = row; i >= 0; i = Categories[i].Upper) open.Add(i);
        Unfold();
    }

    internal void Fold(int row) { if (!open.Remove(row)) open.Add(row); Unfold(); }
    public bool IsOpen(int row) => Categories[row].AlwaysOpen || open.Contains(row);

    void Unfold()
    {
        rows.Clear();
        for (int i = 0; i < Categories.Count; i++)
        {
            bool shown = true;
            for (int up = Categories[i].Upper; up >= 0 && shown; up = Categories[up].Upper) shown = IsOpen(up);
            if (shown) rows.Add(i);
        }
    }

    // ---- how the list is sorted and narrowed

    public IReadOnlyList<MeratChoice> Sorts { get; internal set; } = [];
    public IReadOnlyList<MeratChoice> Jobs { get; internal set; } = [];
    public int Sort { get; internal set; }
    public int Job { get; internal set; }
    /// <summary>0 for men, 1 for women, 2 for all.</summary>
    public int Gender { get; internal set; } = 2;
    public bool HasGender { get; internal set; }
    public bool HasJob { get; internal set; }

    // ---- the offers

    /// <summary>The list is what the market picked: it cannot be sorted. The designers' has two lists.</summary>
    public bool Best { get; internal set; }
    /// <summary>The first page of the designers has two boards, also while one has nothing.</summary>
    public bool Two => Best && Tab == MeratMarketView.Designers;
    public List<MarketRow> Rows { get; private set; } = new();
    public List<MarketRow> Second { get; private set; } = new();
    /// <summary>All offers there are, or the ones the answer brought.</summary>
    public int Count { get; private set; }
    /// <summary>The page that shows, from 1.</summary>
    public int Number { get; internal set; } = 1;
    public bool Ended { get; private set; } = true;
    /// <summary>The text in the place of an empty list; "" for the page's own one.</summary>
    public string Empty { get; internal set; } = "";
    /// <summary>An answer came since the list was asked for.</summary>
    public bool Filled { get; private set; }
    /// <summary>Goes up when the page has other offers.</summary>
    public int Fill { get; private set; }

    /// <summary>All the page's offers are in <see cref="Rows"/>; else those of the page that shows.</summary>
    public bool Whole { get; private set; } = true;
    public int Each => Kind is MarketPageKind.Cards or MarketPageKind.Sets ? MeratMarketView.PerCards : MeratMarketView.PerPage;
    bool Paged => Kind is MarketPageKind.Cards or MarketPageKind.Sets or MarketPageKind.Shop or MarketPageKind.Saved or MarketPageKind.Search;

    const int Held = 5;
    /// <summary>The first and the last of the pages whose offers are held.</summary>
    public int FirstHere => Whole || Best ? 1 : (Number - 1) / Held * Held + 1;
    public int LastHere => FirstHere + Math.Max(1, (Count + Each - 1) / Each) - 1;
    public bool Here(int page) => page >= FirstHere && page <= LastHere;
    public bool CanTurn(int by) => Paged && Filled && Number + by >= 1 && (Here(Number + by) || by < 0 || !Whole && !Best && !Ended);
    /// <summary>The pages there are, 0 while more can follow than are known.</summary>
    public int Last => Whole || Best || Ended ? LastHere : 0;

    /// <summary>The pages with a number of their own, five at a time; the arrows beside them go to the five before and after.</summary>
    public int FirstNumber => (Number - 1) / Held * Held + 1;
    public int LastNumber => Math.Max(Number, Math.Min(FirstNumber + Held - 1, LastHere));
    public bool CanJump(int by) => Paged && Filled && (by < 0 ? FirstNumber > 1 : Here(FirstNumber + Held) || !Whole && !Best && !Ended);
    public int JumpTo(int by) => by < 0 ? FirstNumber - 1 : FirstNumber + Held;

    /// <summary>The offers of the page that shows.</summary>
    public IEnumerable<MarketRow> Shown => !Paged || !Whole ? Rows : Rows.Skip((Number - 1) * Each).Take(Each);
    public int ShownCount => !Paged || !Whole ? Rows.Count : Math.Clamp(Rows.Count - (Number - 1) * Each, 0, Each);
    public MarketRow At(int i) => (!Paged || !Whole ? i : (Number - 1) * Each + i) is >= 0 and var at && at < Rows.Count && i < Math.Max(Each, Paged ? 0 : Rows.Count) ? Rows[at] : null;

    internal void Clear()
    {
        (Rows, Second, Count, Number, Ended, Empty, Filled) = (new(), new(), 0, 1, true, "", false);
        Fill++;
    }

    internal void SetWhole(List<MarketRow> list, List<MarketRow> second = null)
    {
        (Rows, Second, Count, Whole, Ended, Empty, Filled) = (list, second ?? new(), list.Count, true, true, "", true);
        Number = Math.Clamp(Number, 1, LastHere);
        unsorted = null;
        Fill++;
    }

    internal void SetPart(List<MarketRow> list, int count, int number, bool ended)
    {
        (Rows, Second, Count, Number, Whole, Ended, Empty, Filled) = (list, new(), count, Math.Max(1, number), false, ended, "", true);
        Fill++;
    }

    internal void SetPage(List<MarketRow> list) { Rows = list; Fill++; }

    public MarketRow Find(string oid) => oid.Length == 0 ? null : Rows.Find(r => r.Oid == oid) ?? Second.Find(r => r.Oid == oid);

    // ---- the favourites: all of a designer's offers are here

    public IReadOnlyList<MarketSeller> Sellers { get; internal set; } = [];
    public int Seller { get; internal set; } = -1;
    public int MostSellers { get; internal set; }
    List<MarketRow> unsorted;

    /// <summary>Sorts the offers by the chosen order and leaves out those of the other gender.</summary>
    internal void SortHere()
    {
        unsorted ??= Rows;
        IEnumerable<MarketRow> list = unsorted;
        if (Gender != 2) list = list.Where(r => r.Gender == 2 || r.Gender == Gender);
        if (Sorts.Count > 0) list = Sorts[Sort].Value switch
        {
            1 => list.OrderByDescending(static r => r.SoldLately),
            6 => list.OrderByDescending(static r => r.SoldInAll),
            _ => list.OrderByDescending(static r => r.Made),
        };
        Rows = list.ToList();
        (Count, Number) = (Rows.Count, 1);
        Fill++;
    }

    // ---- the own shop

    public string About { get; internal set; } = "";
    public string Earned { get; internal set; } = "";
    public bool CanCollect { get; internal set; }
    /// <summary>0 nothing asked for, 1 the sum is being counted, 2 it can be taken.</summary>
    public int Collecting { get; internal set; }
    public string CollectText { get; internal set; } = "";
    public string Counter { get; internal set; } = "";

    // ---- the home of the older layout

    public IReadOnlyList<MarketBannerPicture> Banners { get; internal set; } = [];
    /// <summary>How long a picture stays, in milliseconds.</summary>
    public int BannerTime { get; internal set; }
}
