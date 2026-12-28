using Ms2.Ui.Items;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The item lock laid out for fingers: the listed items left, the bag they come from in the middle, and right the two tabs, what to do and
/// the large button. A tap on an item of the bag lists it, a second one takes it off the list. What it shows and what its button does are the
/// desktop window's (<see cref="ItemLockView"/>).
/// </summary>
public sealed class PhoneLockWindow : PhoneWorkWindow
{
    public ItemLockView View { get; } = new();
    readonly PhoneSheet about = new();
    int shownItems;

    /// <summary>An item of the bag is to be listed; a listed one is to go.</summary>
    public Action<Item> PutIn = static _ => { };
    public Action<long> TakeOut = static _ => { };

    public PhoneLockWindow(PhoneKit kit) : base(kit)
    {
        View.CentredSize = (M.Screen.Width, M.Screen.Height);
        View.CoversStage = true;
        View.Back = TakeBack;
        View.Moved = () => { Mark(item); Mark(items); Mark(materials); Wake(); };
        ItemAt = View.ItemIn;
    }

    public void Begin()
    {
        SetTitle(T("$s_itemlock_title"), null);
        MarkAll();
    }

    public override bool ShowsFilm => false;
    protected override bool Has(long uid)
    {
        foreach (var s in View.Slots) if (s?.Item?.Uid == uid) return true;
        return false;
    }
    protected override void ItemTapped(Item item) { if (Has(item.Uid)) TakeOut(item.Uid); else PutIn(item); }

    protected override void BuildItem()
    {
        var room = Whole(item);
        var listed = View.Slots.Where(static s => s != null).Select(static s => s.Name).ToArray();
        if (listed.Length == 0)
        {
            shownItems = 0;
            about.Clear();
            about.Lines.AddRange(PhoneMarkup.Plain(T(View.About), PhoneKit.White, PhoneLineKind.Main));
            item.List.Clear();
            SheetLines(item, about, room);
            return;
        }
        int g = M.Gap, columns = Math.Max(1, (room.W + g) / (Math.Max(M.S(156), M.Tap) + g)), cell = (room.W + g) / columns - g;
        Grid(item, room, cell, listed, uid => TakeOut(uid), static _ => false);
        if (listed.Length > shownItems) item.List.Show(item.List.Parts[^1]);
        shownItems = listed.Length;
    }

    protected override void BuildMaterials()
    {
        materials.Parts.Add(Kit.Button("submit", FootOf(materials), T(View.Button), View.Press, PhoneLook.Yellow, View.Ready ? null : "", M.Big));
        var room = ContentOf(materials);
        PhoneKit.Cell Page(int tab) => new("page " + tab, T(ItemLockView.TabLabel(tab)), () => View.PickTab(tab), Look: tab == View.Tab ? PhoneLook.Yellow : PhoneLook.Grey);
        Kit.ButtonRow(materials.Parts, "pages", new PhoneRect(room.X, room.Y, room.W, M.Button), [Page(ItemLockView.Lock), Page(ItemLockView.Unlock)], M.S(42), M.S(28));
    }
}

/// <summary>The phone's item lock on the stage of the dialogs, on the controller of the desktop window.</summary>
public sealed class PhoneLockHost : PhoneWindowHost
{
    public readonly PhoneLockWindow Window;
    readonly ItemLockDialogController controller;

    public PhoneLockHost(ItemLockDialogController controller, PhoneLockWindow window)
        : base(controller.Movie, window, StoreWindowHost.StageWidth, StoreWindowHost.StageHeight)
    {
        (this.controller, Window) = (controller, window);
        window.Translate = Localize;
        window.Tip = binding => controller.GetSlotTooltip(binding) as IReadOnlyDictionary<string, object>;
        window.Common = key => controller.Model?.Tables.Common(key);
        window.SlotMembers = controller.SlotMembers;
        window.CloseAsked = controller.Close;
        window.PutIn = controller.SelectFromInventory;
        window.TakeOut = controller.TakeOut;
        window.View.Opening = host =>
        {
            var e = Build(host);
            window.Begin();
            return e;
        };
        window.View.Report = (name, args) => controller.OnCallback(name, args);
        controller.Native = window.View;
    }

    public override void Release()
    {
        if (controller.Native == Window.View) controller.Native = null;
        Window.Closed();
    }
}
