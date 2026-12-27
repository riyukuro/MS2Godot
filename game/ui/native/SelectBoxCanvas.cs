using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>Draws <see cref="SelectBoxWindow"/> with the pictures of its movie.</summary>
sealed partial class SelectBoxCanvas : RewardCanvas
{
    static readonly StringName NodeName = "SelectBoxCanvas";
    public const string Movie = "uiselectitemboxdialog";
    const string Dialog = "UISelectItemBoxDialog", Tile = "SelectItemBox_ItemRenderer", Ok = Dialog + "/m_okButton", Exit = Dialog + "/m_close",
        Count = "m_selectedCount", Notice = "m_selectNotice";
    const int Tiles = SelectBoxWindow.ShownTiles, Picks = SelectItemBoxState.SlotCount;

    readonly SelectBoxWindow win;
    readonly Part[] marks = new Part[Tiles];
    readonly DrawLayer[] lights = new DrawLayer[Tiles];
    readonly int[] rows = new int[Tiles];
    DrawLayer words, grounds;

    public SelectBoxCanvas(SelectBoxWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        Name = NodeName;
    }

    static NativePicture BackOf(NativePictures pics) => pics.Part(Dialog, "back", static (n, _) => n == null, 0, Transform2D.Identity);
    /// <summary>What lies over the item of a tile: the light under the mouse and the box with its hook.</summary>
    static NativePicture MarkOf(NativePictures pics, int frame) => pics.Part(Tile, "mark", static (n, _) => n != "m_icon", frame, Transform2D.Identity);

    /// <summary>Names every picture the window draws, so that they are read ahead off the main thread.</summary>
    public static void Ask(NativePictures pics)
    {
        BackOf(pics);
        EmptyOf(pics);
        Only(pics, Dialog, Count);
        Only(pics, Dialog, Notice);
        Rests(pics, Ok);
        Rests(pics, Exit);
        Rests(pics, Tile, frame => MarkOf(pics, frame));
        AskCommon(pics, true);
    }

    protected override void Make()
    {
        var back = NewLayer();
        DrawPicture(back, BackOf(pics), Vector2.Zero);
        DrawRich(back, Field(BackOf(pics)), assets.Str(SelectBoxBoard.Title), Vector2.Zero, shrinks: true);
        for (int i = 0; i < Tiles; i++) DrawPicture(back, EmptyOf(pics), At(win.BoxOf(new(RewardPart.Tile, win.List.First * SelectBoxWindow.Columns + i))));
        grounds = NewLayer();
        for (int i = 0; i < Tiles; i++) NewSlot(new(RewardPart.Tile, i));
        for (int i = 0; i < Picks; i++) NewSlot(new(RewardPart.Slot, i));
        for (int i = 0; i < Tiles; i++)
        {
            marks[i] = NewPart(Tile, i, DrawMark);
            lights[i] = NewLayer(true);
            rows[i] = -1;
        }
        words = NewLayer();
        NewButton(Exit, new(RewardPart.Close));
        NewButton(Ok, new(RewardPart.Button), () => win.Board.Label);
        NewBar();
        MakeGlow();
    }

    protected override RewardHit SlotHit(int shown) =>
        shown >= Tiles ? new(RewardPart.Slot, shown - Tiles) : win.RowAt(shown) is >= 0 and var row ? new(RewardPart.Tile, row) : default;

    protected override void Fill()
    {
        var d = win.TakeDirty();
        if ((d & RewardDirty.Texts) != 0) DrawWords();
        if ((d & RewardDirty.Slots) != 0) { DrawGrounds(); DrawSlots(); }
        if ((d & (RewardDirty.Slots | RewardDirty.Light)) != 0) { ShowMarks(); DrawGlow(); }
        if ((d & (RewardDirty.Texts | RewardDirty.Buttons)) != 0) DrawButtons();
        if ((d & (RewardDirty.Slots | RewardDirty.Scroll)) != 0) DrawBar();
    }

    void DrawWords()
    {
        words.Clear();
        bool none = win.Board.Picked.Count == 0;
        var t = Field(Only(pics, Dialog, none ? Notice : Count));
        if (none) DrawAllLines(words, t, win.Board.Text, Vector2.Zero);
        else DrawTextWithin(words, t, win.Board.Text, Vector2.Zero, t.Rect.Size.X - 4);
    }

    void DrawGrounds()
    {
        grounds.Clear();
        for (int i = 0; i < win.Board.Picked.Count && i < Picks; i++) DrawPicture(grounds, EmptyOf(pics), At(win.BoxOf(new(RewardPart.Slot, i))));
    }

    void ShowMarks()
    {
        for (int i = 0; i < Tiles; i++)
        {
            int row = win.RowAt(i);
            if (row != rows[i]) { Hide(marks[i]); lights[i].Clear(); rows[i] = row; }
            if (row < 0) continue;
            string state = StateOf(new(RewardPart.Tile, row));
            if (win.Board.Has(row)) state = state switch { "over" => "selected_over", "down" => "selected_down", _ => "selected_up" };
            if (marks[i].State != state) Show(marks[i], state);
        }
    }

    void DrawMark(Part p)
    {
        var at = At(win.BoxOf(new(RewardPart.Tile, win.List.First * SelectBoxWindow.Columns + p.Index)));
        var pic = MarkOf(pics, p.Frame);
        DrawPicture(p.Layer, pic, at);
        lights[p.Index].Clear();
        DrawPicture(lights[p.Index], pic, at, true);
    }

    protected override void AskNear()
    {
        for (int i = 0; i < SelectBoxWindow.Columns; i++) { NearRow(win.RowAt(i - SelectBoxWindow.Columns)); NearRow(win.RowAt(i + Tiles)); }
    }
    void NearRow(int row)
    {
        if (row >= 0 && win.BindingOf(new(RewardPart.Tile, row)) is { } binding) Near(win.Read(binding, look).Icon);
    }
}
