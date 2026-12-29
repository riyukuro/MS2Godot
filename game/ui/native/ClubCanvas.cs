using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The clubs drawn by the engine (<see cref="ClubWindow"/>) from the pictures of the game's own movie.</summary>
public sealed partial class ClubCanvas : PlacedCanvas
{
    public const string Movie = "uiclubdialog";
    const string Dialog = "UIClubDialog", Paper = "club_data_bg", Row = "UIClubDialog_Renderer", Empty = "club_empty", Category = "export_renderer_category", Small = "export_btn_type_d_a", Title = "export_label_title";
    const string Shade = "m_bg", Photo = "m_profilePhotoBg", Medal = "m_masterIcon", PersonName = "m_name", Info = "m_info", Place = "m_location", ClubName = "m_clubName", Count = "m_memberCount";
    const double CategoryWide = 137, SmallWide = 70;
    /// <summary>The window's sign lies over the light of its bar.</summary>
    const int SignDepth = 28;
    const int Rows = 21;
    /// <summary>The leader's name makes room for the medal; between a club's name and its count; between a member's texts; the place ends this much before its field.</summary>
    const float MedalWide = 35, CountGap = 5, Gap = 8, PlaceLeft = 2;
    const float CategoryLower = 5.5f;
    static readonly Color away = new(0x707070ff);
    static readonly StringName NodeName = "ClubCanvas";
    static readonly Func<string, string, bool> unnamed = static (n, _) => n == null;

    readonly ClubView view;

    public ClubCanvas(ClubWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        view = host.Window.View;
        Name = NodeName;
    }

    static NativePicture Bare(NativePictures p, string symbol) => p.Part(symbol, "ground", unnamed, 0, Transform2D.Identity);
    static NativePicture Sign(NativePictures p) => p.Part(Dialog, "sign", unnamed, 0, Transform2D.Identity, null, SignDepth, SignDepth);

    public static void Ask(NativePictures p)
    {
        AskCommon(p, null, 0);
        AskStretched(p, Category, ClubWindow.ClubWide / CategoryWide);
        AskStretched(p, Small, ClubWindow.DeedWide / SmallWide);
        Frame(p, Dialog); Sign(p); Bare(p, Paper); Bare(p, Empty);
        foreach (string s in new[] { "m_categoryBg", "m_lineBg" }) Only(p, Dialog, s);
        foreach (string s in new[] { Shade, Photo, Medal, PersonName, Info, Place }) Only(p, Row, s);
        foreach (string s in new[] { ClubName, Count }) Only(p, Paper, s);
        Only(p, Empty, TextField);
    }

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, Frame(pics, Dialog), Vector2.Zero);
        DrawPicture(front, Sign(pics), Vector2.Zero);
        DrawText(front, Named(pics.Get(Title), TextField), assets.Str(ClubView.Title), pics.PlaceOf(Dialog, "m_title") ?? At(78, 19));
        if (view.Club is not { } club)
        {
            var at = pics.PlaceOf(Dialog, "m_clubEmpty") ?? At(140, 268);
            DrawPicture(back, Bare(pics, Empty), at);
            DrawWrapped(back, Named(Only(pics, Empty, TextField), TextField), assets.Str(ClubView.None), at);
            return;
        }
        DrawPicture(back, Only(pics, Dialog, "m_categoryBg"), Vector2.Zero);
        DrawPicture(back, Only(pics, Dialog, "m_lineBg"), Vector2.Zero);
        // the list has its rows also where there is no club
        for (int i = view.Clubs.Count; i < Rows; i++) DrawPicture(back, pics.Get(Category, 0, Scaled(ClubWindow.ClubWide / CategoryWide, 1)), At(ClubWindow.ClubX, ClubWindow.ClubY + i * ClubWindow.ClubHigh));
        var paper = At(ClubWindow.PaperX, ClubWindow.PaperY);
        DrawPicture(back, Bare(pics, Paper), paper);
        PictureText name = Named(Only(pics, Paper, ClubName), ClubName), count = Named(Only(pics, Paper, Count), Count);
        DrawText(back, name, club.Name, paper);
        DrawText(back, count, club.Count, paper + At(name.Rect.Position.X + (float)TextWidth(name, club.Name) + CountGap - count.Rect.Position.X, 0));
        if (club.BuffIcon is { } buff) GroundIcon(new Rect2(paper + (pics.PlaceOf(Paper, "m_clubBuffIcon") ?? At(503, 13)), At(36, 36)), buff);
        for (int i = 0; i < view.Members.Count; i++) DrawPerson(back, front, view.Members[i], At(ClubWindow.MemberX, ClubWindow.MemberY + i * ClubWindow.MemberHigh));
    }

    void DrawPerson(DrawLayer back, DrawLayer front, ClubPerson m, Vector2 at)
    {
        if (m.Away) DrawPicture(back, Only(pics, Row, Shade), at);
        DrawPicture(back, Only(pics, Row, Photo), at);
        if (m.Picture.Length > 0) GroundIcon(new Rect2(at + At(10, 8), At(40, 40)), m.Picture);
        if (m.Leader) DrawPicture(front, Only(pics, Row, Medal), at);
        Color? color = m.Away ? away : null;
        PictureText name = Named(Only(pics, Row, PersonName), PersonName), info = Named(Only(pics, Row, Info), Info), place = Named(Only(pics, Row, Place), Place);
        var right = at + At(m.Leader ? MedalWide : 0, 0);
        DrawTextWithin(front, name, m.Name, right, name.Rect.Size.X - 4, color);
        DrawTextWithin(front, info, m.Info, right, info.Rect.Size.X - 4, color);
        // the original writes a long place over the name and the job
        float end = right.X + info.Rect.Position.X + 2 + Mathf.Min(info.Rect.Size.X - 4, (float)Math.Max(TextWidth(name, m.Name), TextWidth(info, m.Info)));
        DrawTextWithin(front, place, m.Place, at - At(PlaceLeft, 0), Mathf.Min(place.Rect.Size.X - 4, at.X + place.Rect.End.X - PlaceLeft - end - Gap), color);
    }

    protected override Face? FaceOf(in Place p) => (ClubSpot)p.Part switch
    {
        ClubSpot.Close => new(Exit),
        ClubSpot.Club => new(Category, view.Clubs[p.Index].Name) { Wide = CategoryWide, Selected = p.Index == view.Chosen, Lower = CategoryLower },
        ClubSpot.Deed => new(Small, ClubView.LabelOf((ClubDeed)p.Index)) { Wide = SmallWide },
        _ => null,
    };
}
