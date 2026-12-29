using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The premium club drawn natively: the picture of <see cref="VipWindow"/>.</summary>
public sealed partial class VipCanvas : PlacedCanvas
{
    public const string Movie = "uivipdialog";
    const string Dialog = "UIVIPDialog", Card = "UIVIPDialog_BenefitItemRenderer", TakeButton = "UIVIPDialog_BenefitItemGetButton", BuyButton = "UIVIPDialog_BuyButton", Bar = "export_scroll", Clock = "export_icon_timer",
        Paper = "ikNode_1", About = "m_benefitDesc", Time = "m_remainTime", ItemName = "m_itemName", Effect = "m_vipEffectIcon";
    /// <summary>The movie puts the clock so far before the text of the time.</summary>
    const float ClockGap = 30;
    const double ItemSize = 70, AboutLine = 26;
    /// <summary>The field of an item's name goes a little under its button.</summary>
    const float OverButton = -4;
    static readonly StringName NodeName = "VipCanvas";
    static readonly string[] texts = ["m_vipDesc", "m_title", "m_benefitTitle", "m_benefitItemTitle", "m_titleDesc"];
    static readonly Func<string, string, bool> ground = static (n, _) => n is null or "m_effect1";

    readonly VipWindow win;
    readonly VipView view;

    public VipCanvas(VipWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        view = win.View;
        Name = NodeName;
    }

    public static void Ask(NativePictures p)
    {
        AskCommon(p, null, 0);
        AskBar(p, Bar, VipWindow.BarWide, 2.17 * VipWindow.BarHigh - 2 * VipWindow.Arrow, 2.44 * VipWindow.BarHigh - 2 * VipWindow.Arrow);
        Boards(p); Only(p, Dialog, Effect);
        foreach (string s in texts) Only(p, Dialog, s);
        Only(p, Dialog, About); Only(p, Dialog, Time); Only(p, Card, ItemName);
        p.Sweep(Clock);
        Rests(p, BuyButton); Rests(p, TakeButton);
        Rests(p, Card, f => p.Part(Card, "face", ground, f, Transform2D.Identity));
        AskSlots(p);
    }

    /// <summary>The frame with the sheet the benefits stand on: a line of the frame lies over the sheet.</summary>
    static NativePicture Boards(NativePictures p) => p.Part(Dialog, "boards", static (n, _) => n is null or Paper, 0, Transform2D.Identity);

    protected override string BarOf(int list) => Bar;

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, Boards(pics), Vector2.Zero);
        DrawPicture(back, Only(pics, Dialog, Effect), Vector2.Zero);
        var time = Named(Only(pics, Dialog, Time), Time);
        var (block, size) = LaidOut(time, view.Remains, true, false);
        float wide = 0;
        foreach (var line in block.Lines) wide = Math.Max(wide, line.Width * size);
        float clock = MathF.Round(time.Rect.End.X - 2 - wide - ClockGap);
        foreach (string s in texts)
        {
            var t = Named(Only(pics, Dialog, s), s);
            // the sentence before the time gives way to a long one
            bool before = t.Rect.Position.X < clock && t.Rect.Position.Y < time.Rect.End.Y && t.Rect.End.Y > time.Rect.Position.Y;
            DrawTextWithin(front, t, assets.Str(t.Initial), Vector2.Zero, before ? Math.Min(t.Rect.Size.X - 4, clock - 6 - t.Rect.Position.X) : t.Rect.Size.X - 4);
        }
        DrawRich(front, time, view.Remains, Vector2.Zero, shrinks: true);
        pics.Sweep(Clock).Draw(front, new Vector2(clock, time.Rect.Position.Y));
    }

    protected override bool HasLight => false;
    protected override Face? FaceOf(in Place p) => (VipSpot)p.Part switch
    {
        VipSpot.Close => new(Exit),
        VipSpot.Buy => new(BuyButton, "$s_vip_dialog_buy_button"),
        VipSpot.Card => new(Card) { Part = ground, Under = true, State = CardState(p.Index) },
        VipSpot.Take => new(TakeButton, "$s_vip_dialog_benefit_item_get_button"),
        _ => null,
    };

    /// <summary>A card is lit too while the mouse is on its button.</summary>
    string CardState(int row) => win.Hover.Index == row && (VipSpot)win.Hover.Part is VipSpot.Card or VipSpot.Take ? "over" : "up";

    protected override void DrawRow(int list, int index, RowView v)
    {
        if (list == 0)
        {
            var t = Named(Only(pics, Dialog, About), About);
            var block = BlockOf(t, assets.Str(t.Initial).TrimEnd());
            t = t with { Rect = new Rect2(0, 0, t.Rect.Size.X, block.Height + 4) };
            DrawBlock(v.Over, t, block, Vector2.Zero, v.Top);
            win.SetAbout(block.Height + 4, block.Count > 1 ? block.Lines[1].Top - block.Lines[0].Top : AboutLine);
            return;
        }
        for (int i = index * VipWindow.InRow; i < Math.Min(view.Rows.Count, (index + 1) * VipWindow.InRow); i++)
        {
            var at = At(i % VipWindow.InRow * VipWindow.CardStep, 0);
            RowSlot(v, at + (pics.PlaceOf(Card, "m_icon") ?? At(40, 17)), ItemSize, view, view.Rows[i].Item, bare: true, ownSigns: true);
            var name = Named(Only(pics, Card, ItemName), ItemName);
            DrawRich(v.Over, name with { Rect = name.Rect.GrowIndividual(0, 0, 0, OverButton) }, view.Rows[i].Name, at, shrinks: true, freely: true);
        }
    }
}
