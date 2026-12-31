using System;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>What the windows of the field and team battles draw alike: a player's row out of the fields of the file's row, the job's sign in it,
/// and the plain bar of their lists, which is there only while the list has more rows than show.</summary>
public abstract partial class PvpListCanvas : PlacedCanvas
{
    protected const string ListBar = "export_scroll", Leave = "export_btn_type_a_186", Details = "export_btn_type_d", NameField = "m_charName", JobSign = "m_job", Gone = "m_offLine";
    /// <summary>The symbol's own width, and how wide a label may be: it leaves the button's two ends free.</summary>
    protected const double DetailsWide = 52, DetailsLetters = 70, LeaveLetters = 156;
    protected static readonly Color Own = new((PhonePvpRankingCard.OwnTone << 8) | 0xffu);

    protected PvpListCanvas(string movie, PlacedWindowHost host, PlacedWindow window, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(movie, host, window, assets, art, image, missing) { }

    protected override bool HasLight => false;
    protected override string BarOf(int list) => ListBar;
    protected override bool BarStays(int list) => false;
    protected override bool TrackStays(int list) => false;

    protected static void AskJobs(NativePictures p) { foreach (int job in PvpJobs.All) p.Get(PvpJobs.Symbol, p.FrameOf(PvpJobs.Symbol, PvpJobs.Label(job))); }
    protected static void AskRow(NativePictures p, string row, string[] fields)
    {
        Only(p, row, NameField); Only(p, row, Gone);
        foreach (string field in fields) Only(p, row, field);
    }

    /// <summary>The own row stands out from the others.</summary>
    protected static Color? ToneOf(PvpRowView r) => r.Me ? Own : null;

    protected void DrawJob(DrawLayer l, string row, PvpRowView r, Vector2 at)
    {
        if (r.Job is { } job && Array.IndexOf(PvpJobs.All, job) >= 0)
            DrawPicture(l, pics.Get(PvpJobs.Symbol, pics.FrameOf(PvpJobs.Symbol, PvpJobs.Label(job))), at + (pics.PlaceOf(row, JobSign) ?? Vector2.Zero));
    }

    protected void Cell(DrawLayer l, string row, string field, string text, PvpRowView r, Vector2 at = default) => One(l, row, field, text, at, color: ToneOf(r));

    /// <summary>The shade of a player who has left.</summary>
    protected void DrawGone(DrawLayer l, string row, PvpRowView r) { if (r.Offline) DrawPicture(l, Only(pics, row, Gone), Vector2.Zero); }
}
