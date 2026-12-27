using System.Globalization;
using Ms2.Avm2;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The item preview laid out for fingers: what the item is left, the figure in the middle, which a finger turns, and at the right thumb
/// the skin colours, the poses and the buttons that bring the figure nearer.
/// </summary>
public sealed class PhonePreviewWindow : PhoneUpgradeWindow, IRewardWindow<PreviewBoard>
{
    const string PosePicture = "component_v1#export_avatar_control_pose_0";
    /// <summary>The pictures of the poses, to be made before the window opens.</summary>
    public static readonly string[] PosePictures = [.. Enumerable.Range(1, PreviewBoard.PoseCount).Select(static i => PosePicture + i.ToString(CultureInfo.InvariantCulture))];

    public PreviewBoard Board { get; private set; } = PreviewBoard.Empty;
    /// <summary>Where the figure stands, in pixels; empty without one.</summary>
    public PhoneRect Figure { get; private set; }
    internal Func<UiHost, AsObject> Opening;
    internal Action<int> PickPose, PickSkin;
    readonly FigureGrip grip;

    public PhonePreviewWindow(PhoneKit kit, Action<string, object[]> say) : base(kit) => grip = new FigureGrip(say);

    public override bool ShowsFilm => false;
    AsObject IRewardWindow.Open(UiHost host) => Opening(host);
    bool IRewardWindow.CoversStage => true;
    bool IRewardWindow.StepBack() => TakeBack();

    public void Start()
    {
        SetTitle(PhoneMarkup.Text(T(PreviewBoard.Title)), null);
        MarkAll();
    }

    public void Show(PreviewBoard board)
    {
        // the picture of the figure is on its own: a pose or a colour lays nothing else out anew
        if (board.Slot != Board.Slot || board.Name != Board.Name) Mark(item);
        if (board.Figure != Board.Figure) Mark(items);
        Board = board;
        Mark(materials);
    }

    protected override void BuildItem()
    {
        values.Clear();
        if (Board.Slot == null) { item.List.Clear(); return; }
        if (TipOf(Board.Slot) is { } tip) ItemSheet.Fill(values, tip, "", "");
        SheetLines(item, values, Head(Board.Name, Board.Slot));
    }

    protected override void BuildItems()
    {
        NoList(items);
        Figure = Board.Figure ? Whole(items) : default;
        if (Board.Figure) items.Parts.Add(new PhonePart { Name = "figure", Kind = PhoneKind.Field, Look = PhoneLook.None, Box = Figure, Slide = Turn });
    }

    protected override void BuildMaterials()
    {
        NoList(materials);
        int g = M.Gap, step = M.Button + g;
        var foot = FootOf(materials);
        var room = ContentOf(materials);
        int bottom = foot.Y - g;
        if (Board.Figure)
            Kit.ButtonRow(materials.Parts, "distance", foot,
                [new("farther", "\u2212", () => grip.Wheel(-1), Again: true), new("nearer", "+", () => grip.Wheel(1), Again: true)], M.Big);
        if (Board.Poses)
        {
            var poses = new List<PhoneKit.Cell>();
            for (int i = 0; i < PreviewBoard.PoseCount; i++)
            {
                int n = i;
                bool drawn = Kit.Font.Shape(PosePictures[i]) > 0;
                poses.Add(new("pose " + i, drawn ? null : (i + 1).ToString(CultureInfo.InvariantCulture), () => PickPose(n), Icon: drawn ? PosePictures[i] : null,
                    Look: Board.Pose == i ? PhoneLook.CellOn : PhoneLook.Grey));
            }
            Kit.ButtonRow(materials.Parts, "poses", new PhoneRect(room.X, bottom - M.Button, room.W, M.Button), poses, M.S(40), M.S(84));
            bottom -= step;
        }
        if (Board.Skins.Count > 0)
        {
            int first = materials.Parts.Count, edge = M.S(18);
            Kit.ButtonRow(materials.Parts, "skins", new PhoneRect(room.X, bottom - M.Button, room.W, M.Button),
                [.. Board.Skins.Select((_, i) => new PhoneKit.Cell("skin " + i, null, () => PickSkin(i), Look: Board.Skin == i ? PhoneLook.CellOn : PhoneLook.Grey))], M.S(40));
            for (int i = 0; i < Board.Skins.Count; i++)
                materials.Parts[first + i].Icons.Add(new PhoneIcon(PhoneIcon.Fill, materials.Parts[first + i].Box.Less(edge), Board.Skins[i].Shown & 0xffffff));
            bottom -= step;
        }
        string message = PhoneMarkup.Text(Board.Message);
        if (message.Length == 0) return;
        var (lines, size) = Largest(message, room.W - 2 * g, bottom - room.Y - g);
        for (int i = 0; i < lines.Count; i++)
            materials.Parts.Add(Kit.Line("message " + i, lines[i], size, room.X + g, room.Y + g + i * PhoneKit.LinePitch(size), PhoneKit.LinePitch(size)));
    }

    // ---- turning the figure

    void Turn(double at)
    {
        // as far on every screen as on the one the layout is drawn for
        double x = at * Figure.W * 1000 / M.S(1000);
        if (grip.Held) grip.Move(x, 0);
        else grip.Take(FigureGrip.Turning, x, 0);
    }

    public override bool Counting => grip.Held || base.Counting;

    public override void Advance(double dt)
    {
        if (!Pressing) grip.Drop();
        base.Advance(dt);
    }
}

/// <summary>That window on the stage of the dialogs.</summary>
public sealed class PhonePreviewHost : PhoneWindowHost
{
    public readonly PhonePreviewWindow Window;
    readonly ItemPreviewController controller;

    public PhonePreviewHost(ItemPreviewController controller, PhonePreviewWindow window)
        : base(controller.Movie, window, StoreWindowHost.StageWidth, StoreWindowHost.StageHeight)
    {
        (this.controller, Window) = (controller, window);
        window.Translate = Localize;
        window.Tip = binding => controller.GetSlotTooltip(binding) as IReadOnlyDictionary<string, object>;
        window.CloseAsked = controller.Close;
        (window.PickPose, window.PickSkin) = (controller.PickPose, controller.PickSkin);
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
