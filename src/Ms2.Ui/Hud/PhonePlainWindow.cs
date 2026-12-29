using Ms2.Ui.Items;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The phone's page of a window whose content is a <see cref="PlainModel"/>: the words, the item slots with their pictures, and an
/// item's details over the page. A window adds its areas.
/// </summary>
public abstract class PhonePlainWindow : PhoneWindow
{
    public const int LayoutWidth = PhonePartySearchWindow.LayoutWidth;

    public Func<string, string> Translate = static key => key;
    /// <summary>The tooltip of a slot's item; null without one.</summary>
    public Func<string, IReadOnlyDictionary<string, object>> Tip = static _ => null;
    /// <summary>What a slot's item shows.</summary>
    public Func<string, List<(string Name, object Value)>, bool> Members = static (_, _) => false;
    /// <summary>What a slot of the page shows: its item's members, and what this page writes on the item.</summary>
    public virtual bool ShownOn(string binding, List<(string Name, object Value)> members) => Members(binding, members);
    protected string T(string key) => Translate(key);
    readonly PhoneSheet details = new();

    protected PhonePlainWindow(PhoneKit kit) : base(kit)
    {
        int close = M.S(248);
        CloseEdges = new PhoneRect(Inside.Right - close, Inside.Y, close, Inside.H);
    }

    /// <summary>The content of an area without buttons at its foot: down to the page's end.</summary>
    protected PhoneRect WholeOf(PhoneArea a) => ContentOf(a) with { H = Inside.Bottom - M.Gap - ContentTop };

    /// <summary>The window opens.</summary>
    public virtual void Start() => MarkAll();
    /// <summary>The window is gone.</summary>
    public virtual void Closed() => Rest();

    /// <summary>Item slots in a list, as many in a row as have room, in the middle (<paramref name="left"/>: at the left edge); a tap
    /// shows an item's details.</summary>
    protected void Items(PhoneArea a, PhoneRect room, IReadOnlyList<string> bindings, Func<int, string> name, bool left = false)
    {
        int g = M.Gap, cell = Math.Max(M.S(156), M.Tap), columns = Math.Max(1, (room.W + g) / (cell + g)), wide = columns * (cell + g) - g;
        Kit.Slots(a.List, room with { X = left || bindings.Count < columns ? room.X : room.X + (room.W - wide) / 2, W = wide }, columns, cell, bindings.Count, name, i => ShowDetails(bindings[i], a.Box));
        for (int i = 0; i < a.List.Parts.Count; i++)
        {
            string binding = bindings[i];
            a.List.Parts[i].Binding = binding;
            a.List.Parts[i].Hold = () => ShowDetails(binding, a.Box);
        }
        a.List.Bar = a.List.Content > a.List.View.H ? new PhoneRect(a.Box.Right - M.S(11), a.List.View.Y, M.S(6), a.List.View.H) : default;
    }

    protected void ShowDetails(string binding, PhoneRect box)
    {
        if (binding == null || Tip(binding) is not { } tip) return;
        details.Clear();
        ItemSheet.Fill(details, tip, "", "");
        (details.Slot, details.Binding) = (0, binding);
        details.Main = new PhoneKit.Cell("item ok", T("$s_worldmap_setting_ok"), ClosePopup, Look: PhoneLook.Yellow);
        OpenPopup("item", box, () =>
        {
            PopupPanel(box.X, box.Y, box.W, box.H);
            BuildSheet(Popup, details);
        });
    }
}

/// <summary>The same with its model.</summary>
public abstract class PhonePlainWindow<TModel> : PhonePlainWindow where TModel : PlainModel, new()
{
    public readonly TModel Model;

    protected PhonePlainWindow(PhoneKit kit, TModel model = null) : base(kit)
    {
        Model = model ?? new TModel();
        PlainModel plain = Model;
        plain.CoversStage = true;
        plain.CentredSize = (M.Screen.Width, M.Screen.Height);
        plain.Back = StepBack;
        plain.Changed = Refreshed;
    }

    /// <summary>What the model shows changed: its areas are laid out anew.</summary>
    protected virtual void Refreshed(PlainDirty what) => MarkAll();
}

/// <summary>A phone's page over the controller that also has the desktop's window.</summary>
public class PhonePlainHost : PhoneWindowHost
{
    public readonly PhonePlainWindow Window;
    readonly Action release;

    PhonePlainHost(string movie, PhonePlainWindow window, Action release) : base(movie, window, GuildWindowHost.StageWidth, GuildWindowHost.StageHeight) =>
        (Window, this.release) = (window, release);

    public static PhonePlainHost Over<TModel>(IPlainOwner<TModel> controller, PhonePlainWindow<TModel> window) where TModel : PlainModel, new()
    {
        var host = new PhonePlainHost(controller.Movie, window, () => { if (controller.Native == window.Model) controller.Native = null; });
        window.Translate = host.Localize;
        window.Tip = binding => controller.GetSlotTooltip(binding) as IReadOnlyDictionary<string, object>;
        window.Members = controller.SlotMembers;
        window.CloseAsked = () => host.Send("onCloseDialog");
        window.Model.Opening = ui =>
        {
            var e = host.Build(ui);
            window.Start();
            return e;
        };
        controller.Native = window.Model;
        return host;
    }

    /// <summary>Without the window the controller is as after its movie's unload.</summary>
    public override void Release()
    {
        release();
        Window.Closed();
    }
}
