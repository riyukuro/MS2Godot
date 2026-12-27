using Ms2.Avm2;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The window that opens a stack of boxes laid out for fingers: a panel in the middle of the darkened screen with the box, how many are
/// open and the button that stops it. A tap beside the panel does nothing, so that a stray finger stops no opening; Back stops it.
/// </summary>
public sealed class PhoneMultiOpenWindow : PhoneWindow, IRewardWindow<MultiOpenBoard>
{
    /// <summary>The width the layout needs at the reference height, between the safe edges.</summary>
    public const int LayoutWidth = PhoneUpgradeWindow.LayoutWidth;
    public const string BoxSlot = "box";
    const string Form = "opening";
    const uint Progress = 0xff5f5f;

    public MultiOpenBoard Board { get; private set; } = MultiOpenBoard.Empty;
    /// <summary>The client's text for a key.</summary>
    public Func<string, string> Translate = static key => key;
    internal Func<UiHost, AsObject> Opening;
    internal Action Cancel;
    bool left;

    protected override bool Framed => false;
    protected override void Build(PhoneArea area) { }

    public PhoneMultiOpenWindow(PhoneKit kit) : base(kit) { }

    AsObject IRewardWindow.Open(UiHost host) => Opening(host);
    bool IRewardWindow.CoversStage => true;
    bool IRewardWindow.StepBack() { Cancel(); return true; }

    public void Start() => OpenPopup(Form, new PhoneRect(0, 0, M.Screen.Width, M.Screen.Height), Lay);
    public void Closed() { left = true; Rest(); }
    protected override void PopupClosed() { if (!left) Start(); }

    public void Show(MultiOpenBoard board)
    {
        Board = board;
        Mark(Popup);
    }

    void Lay()
    {
        int g = M.Gap, wide = Math.Min(M.S(1000), M.SafeRight - M.SafeLeft - 2 * g), slot = M.S(188), count = M.S(84), button = Math.Max(M.Foot, M.Hit(9));
        int inner = wide - 4 * g, size = M.Text(44), pitch = PhoneKit.LinePitch(size);
        var words = Kit.Wrap([new PhoneRun(PhoneMarkup.Text(Translate(MultiOpenBoard.Message)), Progress)], size, inner);
        int high = 2 * g + g + slot + g + count + words.Count * pitch + 2 * g + button;
        var inside = PopupPanel(M.SafeLeft + (M.SafeRight - M.SafeLeft - wide) / 2, M.SafeTop + Math.Max(0, M.SafeBottom - M.SafeTop - high) / 2, wide, high);
        int middle = inside.X + inside.W / 2, y = inside.Y + g;
        var box = Kit.SlotAt(BoxSlot, 0, new PhoneRect(middle - slot / 2, y, slot, slot), null);
        box.Binding = Board.Binding;
        Popup.Parts.Add(box);
        y += slot + g;
        Popup.Parts.Add(Kit.Text("count", PhoneMarkup.Text(Board.Count), M.Big, PhoneKit.White, middle, y + count / 2, PhoneAlign.Middle, inner));
        y += count;
        for (int i = 0; i < words.Count; i++, y += pitch)
            Popup.Parts.Add(Kit.Text("words " + i, string.Concat(words[i].Select(static r => r.Text)), size, Progress, middle, y + pitch / 2, PhoneAlign.Middle, inner));
        Popup.Parts.Add(Kit.Button("cancel", new PhoneRect(inside.X + g, inside.Bottom - button, inside.W - 2 * g, button), PhoneMarkup.Text(Translate("$s_common_cancel")), Cancel, size: M.Big));
    }
}

/// <summary>That window on the stage of the dialogs.</summary>
public sealed class PhoneMultiOpenHost : PhoneWindowHost
{
    public readonly PhoneMultiOpenWindow Window;
    readonly ItemMultiOpenBoxController controller;

    public PhoneMultiOpenHost(ItemMultiOpenBoxController controller, PhoneMultiOpenWindow window)
        : base(controller.Movie, window, StoreWindowHost.StageWidth, StoreWindowHost.StageHeight)
    {
        (this.controller, Window) = (controller, window);
        window.Translate = Localize;
        window.Cancel = () => Send("OnCancel");
        window.Opening = host =>
        {
            var e = Build(host);
            window.Start();
            return e;
        };
        controller.Native = window;
    }

    public string Movie => controller.Movie;
    public bool Members(string binding, List<(string Name, object Value)> members) => RewardWindowHost.Members(Host, binding, members);

    public override void Release()
    {
        if (controller.Native == Window) controller.Native = null;
        Window.Closed();
    }
}
