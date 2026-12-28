namespace Ms2.Ui.Hud;

/// <summary>One look of a category: an item the character can be made with.</summary>
/// <param name="SkinGround">The picture lies on the colour of skin (a face, a cosmetic).</param>
/// <param name="Editable">It can be sized, turned or moved.</param>
public sealed record CreationItem(int Id, string Name, string Icon, bool Editable = false, int SaleTag = 0, bool SkinGround = false);

/// <summary>What the character wears of a category; no item (0) after an overall gave way to a top.</summary>
/// <param name="Color">0xRRGGBB, null for an item without colours.</param>
public readonly record struct CreateLine(int Id, string Name, uint? Color);

/// <summary>One size of the shown item, as the page shows it.</summary>
public sealed class CreateSize(int id, double current, double least, double most, string label)
{
    public readonly int Id = id;
    public readonly double Least = least, Most = most;
    public readonly string Label = label;
    public double Current = current;
    public double Share => Most > Least ? Math.Clamp((Current - Least) / (Most - Least), 0, 1) : 0;
}

/// <summary>What can be changed at the shown item itself: sizes, the angle, places to choose.</summary>
public sealed class CreateCustom
{
    /// <summary>A turn has these many whole degrees (the page's angle goes from 0 to one less).</summary>
    public const int Turn = 360;
    public string Name = "", Movie = "";
    public IReadOnlyList<CreateSize> Sizes = [];
    public int? Degree;
    /// <summary>The pictures of the places, and the chosen one; -1 after the part was moved by hand.</summary>
    public IReadOnlyList<string> Positions = [];
    public int Picked = -1;
}

/// <summary>
/// The look page of the character creation (uicameraeditdialog.cpp): seven categories of which one is open, its items and colours, what
/// can be changed at the shown item, and what a press reports. The controller fills it; it decides nothing about the character.
/// </summary>
public sealed class CreateView : WindowView
{
    public const string BackCall = "OnSceneLobbySelect", CreateCall = "OnCreate", GenderCall = "OnChangeGender", RandomCall = "OnRandom", TabCall = "OnChangeTab", CategoryCall = "OnChangeCategory",
        ItemCall = "OnChangeItem", ColorCall = "OnChangeColor", DegreeCall = "OnChangeDegree", PositionCall = "OnChangePosition", SizeCall = "OnChangeSize", GuideCall = "OnClickGuide";
    public const int Categories = 7, Skin = 3;
    /// <summary>The names of the categories, in their order.</summary>
    public static readonly string[] Names = ["$s_charcreate_category_hair", "$s_charcreate_category_face", "$s_charcreate_category_makeup", "$s_charcreate_category_skin",
        "$s_charcreate_category_clothes", "$s_charcreate_category_pants", "$s_charcreate_category_shoes"];

    /// <summary>Something else is shown now.</summary>
    public Action Moved = static () => { };
    /// <summary>Only a slider or the chosen place of the shown item changed.</summary>
    public Action Slid = static () => { };
    /// <summary>The page takes presses.</summary>
    public Func<bool> Takes = static () => true;

    public int Gender { get; private set; }
    public string Server { get; private set; } = "";
    public string ServerIcon { get; private set; } = "";
    /// <summary>The open category, -1 before the page is filled.</summary>
    public int Category { get; private set; } = -1;
    readonly CreateLine[] lines = new CreateLine[Categories];
    public CreateLine Line(int category) => lines[category];
    readonly IReadOnlyList<CreationItem>[] items = new IReadOnlyList<CreationItem>[Categories];
    /// <summary>The items of the open category.</summary>
    public IReadOnlyList<CreationItem> Items => Category >= 0 && items[Category] is { } list ? list : [];
    /// <summary>The place of the worn item among the open category's, -1 for none.</summary>
    public int Chosen
    {
        get
        {
            var list = Items;
            for (int i = 0; i < list.Count; i++) if (list[i].Id == lines[Category].Id) return i;
            return -1;
        }
    }
    public IReadOnlyList<uint> Colors { get; private set; } = [];
    public int ChosenColor { get; private set; } = -1;
    public CreateCustom Custom { get; private set; }

    /// <summary>The request is out: only its answer goes on.</summary>
    public bool Busy { get; private set; }
    /// <summary>The page is on its way out: nothing is taken any more.</summary>
    public bool Leaving { get; private set; }
    /// <summary>The stage at the window's own scale.</summary>
    public (double Width, double Height) Stage { get; private set; } = (CreateWindow.StageWidth, CreateWindow.StageHeight);

    // ---- filled by the controller

    public void Fill(int gender, string server, string icon)
    {
        (Gender, Server, ServerIcon, Leaving) = (gender, server ?? "", icon ?? "", false);
        Moved();
    }

    /// <summary>Another character stands there: every category is made anew when it opens.</summary>
    public void NewCharacter(int gender)
    {
        Gender = gender;
        Array.Clear(items);
        (Colors, ChosenColor, Custom) = ([], -1, null);
        Moved();
    }

    public void SetLine(int category, CreateLine line)
    {
        if (lines[category] == line) return;
        lines[category] = line;
        Moved();
    }

    public void SetItems(int category, IReadOnlyList<CreationItem> list) { items[category] = list; Moved(); }
    public void SetColors(IReadOnlyList<uint> colors, int chosen) { (Colors, ChosenColor) = (colors, chosen); Moved(); }
    public void SetCustom(CreateCustom custom) { if (Custom == null && custom == null) return; Custom = custom; Moved(); }
    public void SetBusy(bool busy) { if (Busy == busy) return; Busy = busy; Moved(); }
    public void SetLeaving() { if (Leaving) return; Leaving = true; Moved(); }

    public void SetStage(double width, double height)
    {
        if (Stage == (width, height)) return;
        Stage = (width, height);
        Moved();
    }

    /// <summary>The part was sized on the character.</summary>
    public void Sized(int id, double value)
    {
        if (Custom?.Sizes.FirstOrDefault(s => s.Id == id) is not { } size || size.Current == value) return;
        size.Current = value;
        Slid();
    }

    /// <summary>The part was turned on the character.</summary>
    public void Turned(int degree)
    {
        if (Custom is not { Degree: { } now } c || now == degree) return;
        c.Degree = degree;
        Slid();
    }

    /// <summary>The part was taken by the hand: it stands at none of the places any more.</summary>
    public void Freed()
    {
        if (Custom is not { Picked: >= 0 } c) return;
        c.Picked = -1;
        Slid();
    }

    // ---- what a press reports

    public bool Free => !Busy && !Leaving && Takes();

    /// <summary>The page stands: its first category, or the one that was open, with what is worn there.</summary>
    public void Start(int category)
    {
        Tell(TabCall, 0);
        Show(category);
    }

    void Show(int category)
    {
        Category = category;
        (Colors, ChosenColor, Custom) = ([], -1, null);
        Tell(CategoryCall, 0, category);
        // an empty slot has no item to show: neither colours nor sizes until one is chosen
        if (Chosen >= 0) Tell(ItemCall, Items[Chosen].Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Moved();
    }

    /// <summary>The character was changed: the open category once more.</summary>
    public void ShowAgain() { if (Category >= 0) Show(Category); }

    public void Open(int category)
    {
        if (!Free || category == Category || category is < 0 or >= Categories) return;
        Show(category);
    }

    public bool Step(int by)
    {
        if (!Free) return false;
        Open(((Category + by) % Categories + Categories) % Categories);
        return true;
    }

    public void Pick(int index)
    {
        if (!Free || index < 0 || index >= Items.Count || index == Chosen) return;
        Custom = null;
        Tell(ItemCall, Items[index].Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    public void PickColor(int index)
    {
        if (!Free || index < 0 || index >= Colors.Count || index == ChosenColor) return;
        ChosenColor = index;
        Tell(ColorCall, index);
        Moved();
    }

    public void Size(int at, double share)
    {
        if (!Free || Custom is not { } c || at < 0 || at >= c.Sizes.Count) return;
        var s = c.Sizes[at];
        double value = s.Least + Math.Clamp(share, 0, 1) * (s.Most - s.Least);
        if (value == s.Current) return;
        s.Current = value;
        Tell(SizeCall, s.Id, value);
        Slid();
    }

    public void Turn(double share)
    {
        if (!Free || Custom is not { Degree: { } now } c) return;
        int degree = (int)Math.Round(Math.Clamp(share, 0, 1) * (CreateCustom.Turn - 1));
        if (degree == now) return;
        c.Degree = degree;
        Tell(DegreeCall, degree);
        Slid();
    }

    public void Place(int at)
    {
        if (!Free || Custom is not { } c || at < 0 || at >= c.Positions.Count || at == c.Picked) return;
        c.Picked = at;
        Tell(PositionCall, at);
        Slid();
    }

    /// <summary>The sliders of the shown item in their order: its sizes, then its angle.</summary>
    public int Sliders => Custom is { } c ? c.Sizes.Count + (c.Degree != null ? 1 : 0) : 0;
    public double ShareOf(int slider) => Custom is not { } c ? 0 : slider < c.Sizes.Count ? c.Sizes[slider].Share : (c.Degree ?? 0) / (double)(CreateCustom.Turn - 1);
    public string LabelOf(int slider) => Custom is { } c && slider < c.Sizes.Count ? c.Sizes[slider].Label : "$s_charcreate_degree";
    public void Slide(int slider, double share)
    {
        if (Custom is not { } c) return;
        if (slider < c.Sizes.Count) Size(slider, share); else Turn(share);
    }

    public void PickGender(int gender) { if (Free && gender != Gender) Tell(GenderCall, gender); }
    public void Random() { if (Free) Tell(RandomCall, Gender); }
    public void Create() { if (Free) Tell(CreateCall); }
    public void Leave() { if (Free) Tell(BackCall); }
    public void Guide() { if (Free) Tell(GuideCall); }
}
