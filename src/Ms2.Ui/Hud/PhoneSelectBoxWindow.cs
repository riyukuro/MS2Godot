using Ms2.Avm2;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The window of a box to pick from laid out for fingers: what the reward tapped last is, all rewards, and the picked ones with the button
/// under them. A tap picks a reward or takes it back; what may be picked and what the button sends is the controller's.
/// </summary>
public sealed class PhoneSelectBoxWindow : PhoneUpgradeWindow, IRewardWindow<SelectBoxBoard>
{
    public SelectBoxBoard Board { get; private set; } = SelectBoxBoard.Empty;
    internal Func<UiHost, AsObject> Opening;
    internal Action<int> Pick;
    internal Action Submit;
    readonly PhoneSheet said = new();
    int shown;

    public PhoneSelectBoxWindow(PhoneKit kit) : base(kit) => ItemAt = binding => string.IsNullOrEmpty(binding) ? 0 : RowOf(binding) + 1;

    public override bool ShowsFilm => false;
    AsObject IRewardWindow.Open(UiHost host) => Opening(host);
    bool IRewardWindow.CoversStage => true;
    bool IRewardWindow.StepBack() => TakeBack();

    public void Start()
    {
        SetTitle(PhoneMarkup.Text(T(SelectBoxBoard.Title)), null);
        MarkAll();
    }

    public void Show(SelectBoxBoard board)
    {
        Board = board;
        if (shown >= board.Rewards.Count) shown = 0;
        Mark(item);
        Mark(items);
        Mark(materials);
    }

    int RowOf(string binding)
    {
        for (int i = 0; i < Board.Rewards.Count; i++) if (Board.Rewards[i] == binding) return i;
        return -1;
    }

    /// <summary>The reward the left side tells about.</summary>
    public int ShownReward => shown;

    void Tap(long reward)
    {
        if (reward == 0) return;
        shown = (int)reward - 1;
        Mark(item);
        // where one is taken the next tap means that one instead: every tap also shows what the reward is
        if (Board.Most == 1 && Board.Picked.Count == 1 && Board.Picked[0] != shown) Pick(Board.Picked[0]);
        Pick(shown);
    }

    protected override void BuildItem()
    {
        values.Clear();
        if (Board.Rewards.Count == 0) { item.List.Clear(); return; }
        string binding = Board.Rewards[shown];
        if (TipOf(binding) is { } tip) ItemSheet.Fill(values, tip, "", "");
        SheetLines(item, values, Head(Board.Names[shown], binding));
    }

    protected override void BuildItems() => Bag(Board.Rewards, Tap, reward => Board.Has((int)reward - 1));

    protected override void BuildMaterials()
    {
        materials.List.Clear();
        materials.Parts.Add(Kit.Button("take", FootOf(materials), PhoneMarkup.Text(Board.Label), Submit, PhoneLook.Yellow, Board.On ? null : "", M.Big));
        var room = ContentOf(materials);
        int picked = Board.Picked.Count, g = M.Gap;
        if (picked == 0)
        {
            said.Clear();
            said.Lines.AddRange(PhoneMarkup.Plain(Board.Text, PhoneKit.White, PhoneLineKind.Main));
            SheetLines(materials, said, room);
            return;
        }
        NoList(materials);
        int head = M.Text(56) + g;
        materials.Parts.Add(Kit.Text("picked", PhoneMarkup.Text(Board.Text), M.Text(44), PhoneKit.Gold, room.X + room.W / 2, room.Y + head / 2, PhoneAlign.Middle, room.W - 2 * M.Gap));
        int y = room.Y + head, free = room.Bottom - y, high = Math.Min(M.Button, (free - (picked - 1) * g) / picked);
        // on the smallest screen the rows keep the size a finger needs and stand closer
        if (high < M.Tap) (high, g) = (M.Tap, Math.Max(0, (free - picked * M.Tap) / Math.Max(1, picked - 1)));
        for (int i = 0; i < picked; i++, y += high + g)
            SlotRow("picked " + i, MaterialSlot + i, new PhoneRect(room.X, y, high, high), Board.Rewards[Board.Picked[i]], Board.Names[Board.Picked[i]], room.Right - M.Gap, materials);
    }
}

/// <summary>That window on the stage of the dialogs.</summary>
public sealed class PhoneSelectBoxHost : PhoneWindowHost
{
    public readonly PhoneSelectBoxWindow Window;
    readonly SelectItemBoxController controller;

    public PhoneSelectBoxHost(SelectItemBoxController controller, PhoneSelectBoxWindow window)
        : base(controller.Movie, window, StoreWindowHost.StageWidth, StoreWindowHost.StageHeight)
    {
        (this.controller, Window) = (controller, window);
        window.Translate = Localize;
        window.Tip = binding => controller.GetSlotTooltip(binding) as IReadOnlyDictionary<string, object>;
        window.CloseAsked = controller.Close;
        (window.Pick, window.Submit) = (controller.Pick, controller.OnOk);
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
