using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The album of the pet window.</summary>
public sealed partial class PetSystemCanvas
{
    const string AlbumPage = "uipetsystemdialog_petcollect", AlbumSheet = "uipetsystemdialog_petcollect_groupdetail", Kind = "uipetsystemdialog_petcollect_petrenderer",
        GroupButton = "export_renderer_category";
    const double GroupWide = 137;
    static readonly Vector2 albumSheet = At(439, 110);

    /// <summary>The ground of a pet's box by the grade it was caught in, the first for one not caught yet.</summary>
    static readonly int[] kindFrames = [0, 5, 10, 15, 20, 24, 29];

    static void AskAlbum(NativePictures p)
    {
        Part(p, AlbumPage); Part(p, AlbumSheet);
        foreach (string s in new[] { TextField, "m_totalCountText" }) Text(p, AlbumPage, s);
        Text(p, AlbumSheet, "m_groupNameText");
        foreach (int f in kindFrames) Part(p, Kind, f);
        AskStretched(p, GroupButton, PetSystemWindow.GroupWidth / GroupWide);
    }

    void DrawAlbum(DrawLayer back)
    {
        var page = pics.Part(AlbumPage, "words", words, 0, Transform2D.Identity);
        DrawPicture(back, page, Vector2.Zero);
        foreach (var t in page.Texts)
            if (words(t.Name, null)) DrawRich(back, t, assets.Str(t.Initial), Vector2.Zero, shrinks: true, freely: true);
        DrawText(back, Named(Text(pics, AlbumPage, "m_totalCountText"), "m_totalCountText"), view.AlbumTotal, Vector2.Zero);
        DrawPetGround(back);
        Whole(back, Part(pics, AlbumSheet), albumSheet);
        DrawText(back, Named(Text(pics, AlbumSheet, "m_groupNameText"), "m_groupNameText"), view.GroupName, albumSheet);
    }

    Face? AlbumFace(in Place p) => (PetSpot)p.Part switch
    {
        PetSpot.Group => new(GroupButton, view.Album[p.Index].Name) { Wide = GroupWide, Selected = p.Index == view.Group, Lower = 5.5f },
        _ => null,
    };

    void AlbumRow(int list, int index, RowView v)
    {
        if (list != 1) return;
        var pets = view.GroupPets;
        for (int i = 0, n = index * PetSystemWindow.KindsInRow; i < PetSystemWindow.KindsInRow && n + i < pets.Count; i++)
        {
            var pet = pets[n + i];
            var at = At(i * PetSystemWindow.KindStep, 0);
            DrawPicture(v.Under, Part(pics, Kind, kindFrames[Math.Clamp(pet.Grade, 0, kindFrames.Length - 1)]), at);
            RowIcon(v, new Rect2(at + At(2, 2), At(56, 56)), pet.Icon, gray: pet.Grade == 0);
        }
    }
}
