namespace Ms2.Ui.Hud;

/// <summary>What the menu over a house shows (<see cref="HomeMenuDialogController"/>): the tools of the state the house is in, and which of
/// them are on or cannot be used now.</summary>
public sealed class HomeMenuView : WindowView
{
    /// <summary>A tool and how it stands.</summary>
    public readonly record struct Item(HomeMenuDialogController.Tool Tool, bool Selected, bool Enabled);

    public Action Moved = static () => { };
    public IReadOnlyList<Item> Items { get; private set; } = [];

    public void Show(IReadOnlyList<Item> items)
    {
        if (items.SequenceEqual(Items)) return;
        Items = items;
        Moved();
    }

    public void Use(HomeMenuDialogController.Tool tool) => Tell(tool.Call);

    /// <summary>Where the menu stands: in the middle of the stage's width, under the display's top line.</summary>
    public void Stand(UiHost host, double stageW)
    {
        host.Set(host.Entity, "x", (stageW - CentredSize.Width * Fit) / 2);
        host.Set(host.Entity, "y", (double)HomeResizeDialogController.AlignY);
    }
}

public enum HomeMenuSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Tool }

/// <summary>The menu over a house for a mouse, in the places of the original's: a row of tools, and at its end the shop, which is larger than
/// the others.</summary>
public sealed class HomeMenuWindow : PlacedWindow
{
    public const double H = 73, Left = 10, Step = 60, ToolY = 11, ToolSize = 52, ShopMiddle = 34, ShopY = 38.75, ShopReach = 33.6, ShopRoom = 10, End = 12;
    const string Shop = "m_blueprintShop";

    static readonly PressSounds sounds = PressSounds.Of((HomeMenuSpot.None, "nothing"), (HomeMenuSpot.Body, "the bar"));

    public HomeMenuView View { get; }
    public Action Resized = static () => { };

    public HomeMenuWindow(HomeMenuView view)
    {
        View = view;
        view.Moved = Moved;
        view.CentredSize = (Width, H);
    }

    void Moved()
    {
        Relay();
        if (View.CentredSize.Width == Width) return;
        View.CentredSize = (Width, H);
        Resized();
    }

    public static bool IsShop(in HomeMenuDialogController.Tool tool) => tool.Button == Shop;
    bool HasShop => View.Items.Count > 0 && IsShop(View.Items[^1].Tool);
    public override double Width => Step * View.Items.Count + End + (HasShop ? ShopRoom : 0);
    public override double Height => H;
    public override double BarHeight => 0;
    public override PressSounds Sounds => sounds;

    /// <summary>A tool keeps its number when the row is another one.</summary>
    static int NumberOf(in HomeMenuDialogController.Tool tool) => Array.IndexOf(HomeMenuDialogController.AllTools, tool);
    public static PlaceHit HitOf(string button) => new((int)HomeMenuSpot.Tool, Array.FindIndex(HomeMenuDialogController.AllTools, t => t.Button == button));
    public HomeMenuView.Item ItemOf(PlaceHit hit)
    {
        foreach (var item in View.Items) if (NumberOf(item.Tool) == hit.Index) return item;
        return default;
    }

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        for (int i = 0; i < View.Items.Count; i++)
        {
            var item = View.Items[i];
            int number = NumberOf(item.Tool);
            if (IsShop(item.Tool)) into.Add((int)HomeMenuSpot.Tool, number, Left + i * Step + ShopMiddle - ShopReach, ShopY - ShopReach, 2 * ShopReach, 2 * ShopReach, 0, !item.Enabled);
            else into.Add((int)HomeMenuSpot.Tool, number, Left + i * Step, ToolY, ToolSize, ToolSize, 0, !item.Enabled);
        }
    }

    public override bool Chosen(PlaceHit hit) => ItemOf(hit).Selected;
    protected override void Click(PlaceHit hit, bool shift) { if (ItemOf(hit).Tool is { Call: not null } tool) View.Use(tool); }
}

/// <summary>The menu over a house drawn by the engine, on the stage of the dialogs. What it reports reaches <see cref="HomeMenuDialogController"/>
/// as the movie's callbacks do.</summary>
public sealed class HomeMenuWindowHost : PlacedWindowHost
{
    public readonly HomeMenuWindow Window;

    public HomeMenuWindowHost(HomeMenuDialogController c) : this(c, new HomeMenuWindow(new HomeMenuView())) { }

    HomeMenuWindowHost(HomeMenuDialogController c, HomeMenuWindow window) : base(c.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (c.Native == window.View) c.Native = null; });
        c.Native = window.View;
        window.Resized = () =>
        {
            Resize();
            c.StandAgain();
        };
    }

    protected override bool Fits => true;
    /// <summary>It is a part of the display: the pad's focus comes to it only when it is asked for.</summary>
    protected override bool PadEntersByItself => false;

    protected override void ShowTooltip(in Place at)
    {
        if (at.Off || Window.ItemOf(at.Hit).Tool is not { TextKey: not null } tool) return;
        // the shop is placed by its middle, and so is its text
        if (HomeMenuWindow.IsShop(tool)) TextTooltip(Localize(tool.TextKey), at.X + HomeMenuWindow.ShopReach, at.Y + HomeMenuWindow.ShopReach, 56, 56, 2);
        else TextTooltip(Localize(tool.TextKey), at.X, at.Y, at.Width, at.Height, 2);
    }
}
