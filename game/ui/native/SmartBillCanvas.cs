using System.Linq;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The bill of an offer drawn natively: the picture of <see cref="SmartBillWindow"/>.</summary>
public sealed partial class SmartBillCanvas : PlacedCanvas
{
    public const string Movie = "uismartrecommendbillingdialog";
    const string Body = "UISmartRecommendBillingDialog_Body", Button = "export_btn_type_a_106";
    const string NameField = "m_itemName", AboutField = "m_storeName", MesoField = "m_meso", ItemField = "m_requireItem";
    /// <summary>The frame for a price in items; the first has mesos and their coin.</summary>
    const int ItemFrame = 5;
    static readonly StringName NodeName = "SmartBillCanvas";

    readonly SmartBillView view;

    public SmartBillCanvas(SmartBillWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        view = host.Window.View;
        Name = NodeName;
    }

    static NativePicture Paper(NativePictures p, bool mesos) => p.Part(Body, "paper", static (n, _) => n is null, mesos ? 0 : ItemFrame, Transform2D.Identity);
    static NativePicture Words(NativePictures p, bool mesos) => p.Part(Body, "words", static (n, _) => n is NameField or AboutField or MesoField or ItemField, mesos ? 0 : ItemFrame, Transform2D.Identity);

    public static void Ask(NativePictures p)
    {
        foreach (bool mesos in new[] { true, false }) { Paper(p, mesos); Words(p, mesos); }
        Rests(p, Button);
        AskSlots(p);
    }

    protected override bool HasLight => false;
    protected override int? LitSlots => OnWindow;

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        var paper = Paper(pics, view.ByMesos);
        DrawPicture(back, paper, Vector2.Zero);
        var labels = paper.Texts.Where(static t => t.Name is null or "").OrderBy(static t => t.Rect.Position.Y).ToArray();
        DrawText(back, labels[0], assets.Str(SmartBillView.Title), Vector2.Zero);
        var words = Words(pics, view.ByMesos);
        Line(NameField, view.Name);
        Line(AboutField, view.About);
        // the name of what is paid with gives way to the label before it
        var label = labels[^1];
        DrawText(back, label, assets.Str(SmartBillView.PriceLabel), Vector2.Zero);
        var cost = Named(words, view.ByMesos ? MesoField : ItemField);
        float from = label.Rect.Position.X + 2 + TextWidth(label, assets.Str(SmartBillView.PriceLabel)) + 6;
        DrawTextWithin(back, cost, view.Cost, Vector2.Zero, Math.Min(cost.Rect.Size.X - 4, cost.Rect.End.X - 2 - from));
        if (view.Item != null) GroundSlot(At(SmartBillWindow.ItemX, SmartBillWindow.ItemY), SmartBillWindow.ItemSize, view, view.Item, hit: new((int)SmartBillSpot.Item));

        void Line(string field, string text)
        {
            if (text.Length == 0) return;
            var t = Named(words, field);
            DrawTextWithin(back, t, text, Vector2.Zero, t.Rect.Size.X - 4);
        }
    }

    protected override Face? FaceOf(in Place p) => (SmartBillSpot)p.Part switch
    {
        SmartBillSpot.Ok => new(Button, SmartBillView.OkLabel) { State = view.Waits ? "disabled" : null },
        SmartBillSpot.Cancel => new(Button, SmartBillView.CancelLabel),
        _ => null,
    };
}
