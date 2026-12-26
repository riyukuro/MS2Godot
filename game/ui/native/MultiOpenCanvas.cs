using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>Draws <see cref="MultiOpenWindow"/> with the pictures of its movie.</summary>
sealed partial class MultiOpenCanvas : RewardCanvas
{
    static readonly StringName NodeName = "MultiOpenCanvas";
    public const string Movie = "uiitemmultiopenboxdialog";
    const string Dialog = "ItemMultiOpenDialog", Cancel = Dialog + "/m_cancel", Count = "m_count", Message = "m_msg";

    readonly MultiOpenWindow win;
    DrawLayer words;

    public MultiOpenCanvas(MultiOpenWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        Name = NodeName;
    }

    static NativePicture BackOf(NativePictures pics) => pics.Part(Dialog, "back", static (n, _) => n is "m_bg" or "m_blackBg", 0, Transform2D.Identity);

    /// <summary>Names every picture the window draws, so that they are read ahead off the main thread.</summary>
    public static void Ask(NativePictures pics)
    {
        BackOf(pics);
        Only(pics, Dialog, Count);
        Only(pics, Dialog, Message);
        Rests(pics, Cancel);
        AskCommon(pics);
    }

    protected override void Make()
    {
        var back = NewLayer();
        DrawPicture(back, BackOf(pics), Vector2.Zero);
        DrawAllLines(back, Field(Only(pics, Dialog, Message)), assets.Str(MultiOpenBoard.Message), Vector2.Zero, marked: true);
        words = NewLayer();
        NewSlot(new(RewardPart.Slot), MultiOpenWindow.SlotScale);
        NewButton(Cancel, new(RewardPart.Button), () => assets.Str("$s_common_cancel"));
        MakeGlow();
    }

    protected override void Fill()
    {
        var d = win.TakeDirty();
        if ((d & RewardDirty.Texts) != 0)
        {
            words.Clear();
            var t = Field(Only(pics, Dialog, Count));
            DrawTextWithin(words, t, win.Board.Count, Vector2.Zero, t.Rect.Size.X - 4);
        }
        if ((d & RewardDirty.Slots) != 0) DrawSlots();
        if ((d & (RewardDirty.Slots | RewardDirty.Light)) != 0) DrawGlow();
        if ((d & (RewardDirty.Texts | RewardDirty.Buttons)) != 0) DrawButtons();
    }
}
