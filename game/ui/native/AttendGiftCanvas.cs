using System.Globalization;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The attendance drawn by the engine (<see cref="AttendGiftWindow"/>) from the pictures of the game's own movie.</summary>
public sealed partial class AttendGiftCanvas : PlacedCanvas
{
    public const string Movie = "uiattendgiftdialog";
    const string Dialog = "UIAttendGiftDialog", Gift = "UIAttendGiftRenderer", EventButton = "AttendGiftTopButton", PayButton = "UIAttendGiftPayAttendButton", Detail = "export_btn_type_d";
    const string Number = "m_index", Count = "m_itemCount", Border = "m_border", Check = "m_check", Dark = "m_darken";
    const double DetailWide = 52;
    // its own field is lower than the coin in it
    static readonly Rect2 words = new(3, 10, 169, 32);
    static readonly Rect2 name = new(5, 3, 190, 50);
    static readonly StringName NodeName = "AttendGiftCanvas";
    static readonly string[] signs = [Dark, Border, Check];

    readonly AttendGiftView view;
    protected override bool HasLight => false;

    public AttendGiftCanvas(AttendGiftWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        view = host.Window.View;
        Name = NodeName;
    }

    static NativePicture Ground(NativePictures p) => p.Part(Gift, "ground", static (n, _) => n == null, 0, Transform2D.Identity);

    /// <summary>A day the event does not have.</summary>
    static NativePicture Unused(NativePictures p) => p.Get(Gift, p.State(Gift, "empty").End);

    public static void Ask(NativePictures p)
    {
        AskCommon(p, null, 0);
        AskStretched(p, Detail, AttendGiftWindow.DetailWidth / DetailWide);
        Frame(p, Dialog);
        Rests(p, EventButton); Rests(p, PayButton);
        Ground(p); Unused(p);
        foreach (string s in signs) Only(p, Gift, s);
        // what an early day is paid with, on its button
        p.InText(MesoCoin); p.InText(MeratCoin);
    }

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        var frame = Frame(pics, Dialog);
        DrawPicture(back, frame, Vector2.Zero);
        DrawText(back, Named(Only(pics, Dialog, TextField), TextField), assets.Str("$s_attend_gift_title"), Vector2.Zero);
        DrawText(back, Named(Only(pics, Dialog, "m_eventPeriod"), "m_eventPeriod"), view.Period, Vector2.Zero);
        if (view.UseLabel == null) DrawText(back, Named(Only(pics, Dialog, "m_footerText"), "m_footerText"), assets.Str("$s_attend_gift_message"), Vector2.Zero);
        PictureText number = Named(Only(pics, Gift, Number), Number), count = Named(Only(pics, Gift, Count), Count);
        for (int i = 0; i < AttendGiftDialogController.SlotCount; i++)
        {
            var (x, y) = AttendGiftWindow.DayAt(i);
            var at = At(x, y);
            DrawPicture(back, i < view.Days.Count ? Ground(pics) : Unused(pics), at);
            if (i >= view.Days.Count) continue;
            var d = view.Days[i];
            if (d.Gift?.Item is { } item)
            {
                GroundIcon(new Rect2(At(x + AttendGiftWindow.DaySize / 2, y + AttendGiftWindow.DaySize / 2), Vector2.Zero), item.Data.IconPath);
                if (d.Count > 1) DrawText(front, count, d.Count.ToString(CultureInfo.InvariantCulture), at);
            }
            DrawText(front, number, (i + 1).ToString(CultureInfo.InvariantCulture), at);
            if (d.Now) DrawPicture(front, Only(pics, Gift, Border), at);
            if (d.Taken) DrawPicture(front, Only(pics, Gift, Check), at);
            if (d.Past) DrawPicture(front, Only(pics, Gift, Dark), at);
        }
    }

    PlaceHit clicked;
    /// <summary>The movie's buttons play a press to its end, however short it was; that end looks as a button under the mouse, or a chosen
    /// one, does.</summary>
    bool Glows(in Place p)
    {
        string state = StateOf(p.Hit);
        if (state == "down") clicked = p.Hit;
        else if (state != "over" && clicked == p.Hit) clicked = default;
        return clicked == p.Hit;
    }

    protected override Face? FaceOf(in Place p) => (AttendSpot)p.Part switch
    {
        AttendSpot.Close => new(Exit),
        AttendSpot.Event => new(EventButton, Plain(view.Events[p.Index])) { Room = name, Selected = p.Index == view.Chosen && !Glows(p), State = Glows(p) ? "down" : null, Wraps = true, Middle = true },
        AttendSpot.Detail => new(Detail, "$s_attend_gift_detail") { Wide = DetailWide },
        AttendSpot.Pay => new(PayButton, view.PayLabel) { Wraps = true, Room = words, State = Glows(p) ? "down" : null },
        AttendSpot.Use => new(PayButton, view.UseLabel) { Wraps = true, Room = words, State = Glows(p) ? "down" : null },
        _ => null,
    };
}
