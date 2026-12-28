using System.Linq;
using Godot;
using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2Godot.Ui;

/// <summary>The own drawing of the windows a scroll opens (<see cref="Native.ScrollCanvas"/>) and when their movies open instead: with the
/// option "Original windows", or when the player's UI packs lack a part.</summary>
public partial class HudScene
{
    /// <summary>The view of one of these windows, from its opening until it has left the stage.</summary>
    sealed class ScrollStage
    {
        public MovieDialog Movie;
        /// <summary>Takes the view off the stage at once; opens the window once more, drawn the way that is chosen now.</summary>
        public Action Drop, Reopen;
    }

    /// <summary>Shows the window of <paramref name="c"/>; <paramref name="again"/> opens it once more with what <paramref name="left"/> says
    /// it leaves.</summary>
    void ShowScroll<T>(ScrollStage stage, ScrollDialogController c, Func<T> left, Action<T> again)
    {
        stage.Drop?.Invoke();
        MovieDialog m = null;
        bool gone = false;
        void Drop()
        {
            if (gone) return;
            gone = true;
            if (stage.Drop == Drop) stage.Drop = null;
            if (stage.Movie == m) stage.Movie = null;
            m?.Host.Unload();
            m?.QueueFree();
        }
        stage.Drop = Drop;
        c.Unloaded += Drop;
        BindBoxAnswers();
        stage.Reopen = () =>
        {
            if (stage.Drop != Drop || c.IsClosed || stage.Movie == null) return;
            var held = left();
            c.Redrawn = true;
            c.Close();
            Drop();
            again(held);
        };
        stage.Movie = m = NewScrollView(c, () => { if (stage.Drop == Drop) stage.Reopen?.Invoke(); });
        uiRoot.AddChild(m);
    }

    /// <summary>A scroll that is used on an item of the bag: it hears of every change of the bag for as long as it is there.</summary>
    void ShowItemScroll(ScrollStage stage, ItemScrollController c, Action<ItemScrollController.Held> again)
    {
        c.Unloaded += WatchBag(c.BagChanged);
        ShowScroll(stage, c, () => c.Unanswered, again);
    }

    // ---- the bag's items a window that has them inside can ask about

    static bool Gear(Ms2Godot.Net.LiveSession live, EquipItem e, ItemData d) => live.Items.TabOf?.Invoke(e.Id) == 0;
    static bool Pets(Ms2Godot.Net.LiveSession live, EquipItem e, ItemData d) => d.IsPetItem;
    static bool GearOrPet(Ms2Godot.Net.LiveSession live, EquipItem e, ItemData d) => d.IsPetItem || Gear(live, e, d);

    IEnumerable<Item> BagOf(Ms2Godot.Net.LiveSession live, Func<Ms2Godot.Net.LiveSession, EquipItem, ItemData, bool> kind)
    {
        foreach (var e in live.Items.All)
            if (hudModel.Tables.Items.Get(e.Id) is { } d && kind(live, e, d) && InventoryController.ToItem(e, hudModel.Tables.Items) is { } item) yield return item;
    }

    /// <summary>A command as the window's movie raises it, for a scripted run in either look.</summary>
    static bool CallScroll(ScrollStage stage, ScrollDialogController c, object[] call)
    {
        if (c.Native == null) stage.Movie.Player.External?.Invoke(stage.Movie.Host.Id, call);
        else c.OnCallback((string)call[0], call[1..]);
        return true;
    }

    readonly DrawnLook[] scrollLooks = [.. ScrollPlan.All.Select(static plan => new DrawnLook(plan.Movie, pics => Native.ScrollCanvas.Ask(pics, plan)))];

    DrawnLook LookOf(ScrollPlan plan) => scrollLooks[ScrollPlan.All.IndexOf(plan)];

    /// <summary>The window's view: drawn natively, else the movie. <paramref name="again"/> opens it once more when a part turns out to be
    /// missing while it is drawn.</summary>
    MovieDialog NewScrollView(ScrollDialogController c, Action again)
    {
        c.Native = null;
        var look = c.Plan == null ? null : LookOf(c.Plan);
        var art = look == null ? null : BoardArt(look);
        if (NewPhoneScrollView(c, look, art, again) is { } phone) return phone;
        var native = art == null ? null : new ScrollWindowHost(c);
        var m = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()), native: native);
        if (native != null)
            m.View.ShowNative(new Native.ScrollCanvas(native, assets, art, m.View.ResolveImage, what =>
            {
                RefuseBoardArt(look, what);
                if (IsInsideTree()) again();
            }));
        return m;
    }

    /// <summary>The window for fingers; null when it is not the one to open now.</summary>
    MovieDialog NewPhoneScrollView(ScrollDialogController c, DrawnLook look, Native.NativeWindowArt art, Action again)
    {
        if (art == null || look.PhoneBroken || PhoneEnchantSet() is not { } set) return null;
        var host = new PhoneScrollHost(c, new PhoneScrollWindow(set.Kit(), c.Plan));
        var m = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()), native: host);
        m.View.ShowNative(new Native.PhoneScrollCanvas(host, assets, set, m.View.ResolveImage, what =>
        {
            GD.PushWarning($"{look.Movie}: the desktop's window opens, the UI packs lack a part of the phone's ({what})");
            look.PhoneBroken = true;
            if (IsInsideTree()) again();
        }));
        return m;
    }

    /// <summary>The windows of scrolls, each with its view.</summary>
    IEnumerable<(ScrollStage Stage, ScrollDialogController Window)> Scrolls =>
    [
        (itemRevertStage, itemRevert), (itemRepackingScrollStage, itemRepackingScroll), (itemSocketScrollStage, itemSocketScroll),
        (itemExtractionScrollStage, itemExtractionScroll), (petExtractionStage, petExtraction),
        (enchantScrollStage, enchantScroll), (itemExchangeScrollStage, itemExchangeScroll),
        (itemRemakeScrollStage, itemRemakeScroll), (petTrainingStage, petTraining),
    ];

    /// <summary>Their views alone, made once: the watch over the phone's screen asks for the open one twice a second.</summary>
    ScrollStage[] ScrollStages => scrollStages ??= [.. Scrolls.Select(static s => s.Stage)];
    ScrollStage[] scrollStages;

    /// <summary>The HUD leaves the tree: every one of these windows goes with it, and with it what it hears from the session and the bag,
    /// which stay.</summary>
    void CloseScrollWindows()
    {
        foreach (var (stage, window) in Scrolls)
        {
            if (window is { IsClosed: false }) window.Close();
            stage.Drop?.Invoke();
        }
    }

    ItemScrollController ScrollFor(Item item) => ItemScrollController.For(item, Scrolls.Select(s => s.Window));

    /// <summary>The window of a scroll for fingers while it is open.</summary>
    PhoneScrollWindow PhoneScroll
    {
        get
        {
            foreach (var stage in ScrollStages) if (stage.Movie?.View?.Native is Native.PhoneScrollCanvas c) return c.Window;
            return null;
        }
    }

    bool SayInPhoneScroll(string text)
    {
        foreach (var stage in ScrollStages) if (stage.Movie?.View?.Native is Native.PhoneScrollCanvas c) return SayInPhone(stage.Movie, c.Window, text);
        return false;
    }

    void RelayoutPhoneScrolls()
    {
        foreach (var stage in ScrollStages) if (stage.Movie?.View?.Native is Native.PhoneScrollCanvas) stage.Reopen?.Invoke();
    }

    void ShowScrollWindows()
    {
        foreach (var (stage, window) in Scrolls)
            if (stage.Movie != null && window is { IsClosed: false, Plan: not null } && (window.Native != null) == Settings.OriginalInventory) stage.Reopen?.Invoke();
    }
}
