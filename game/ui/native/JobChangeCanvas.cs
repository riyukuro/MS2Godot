using System.Globalization;
using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2Godot.Ui.Native;

/// <summary>The preview of a job drawn natively: the picture of <see cref="JobChangeWindow"/>.</summary>
public sealed partial class JobChangeCanvas : PlacedCanvas
{
    public const string Movie = "uijobchangedialog";
    const string Dialog = "jobchange_body", Portrait = "UIJobChangeDialog_fla.mc_illust_3", Stat = "UIJobChangeDialog_fla.mc_stat_4", JobIcon = "export_job_icon_main",
        Stars = "UIJobChangeDialog_fla.icon_control_level_5", Skill = Dialog + "/m_skill0", Light = "UIJobChangeDialog_fla.bg_skill_info_over_m_10",
        PortraitPart = "m_illust", StatPart = "m_stat", IconPart = "m_jobIcon", StarsPart = "m_difficulty", Name_ = "skillName", Level = "skillLevel";
    /// <summary>The portrait stands on the ground below this depth, everything else over it; the film and its mask come after <see cref="Last"/>.</summary>
    const int First = 5, Last = 95;
    static readonly StringName NodeName = "JobChangeCanvas";
    static readonly string[] fields = ["m_mainJobName", "m_subJobName", "m_jobDesc", "m_jobHistory"];
    static readonly Rect2 iconIn = Box(4, 3, 60, 60);
    /// <summary>Between the main name and the other one behind it, and between the word for the difficulty and its stars.</summary>
    const float NameGap = 8, StarGap = 8;
    /// <summary>The texts below this height are the difficulty's word, the ones above it stand round the diagram.</summary>
    const float DifficultyY = 540;

    readonly JobChangeView view;
    readonly WindowFilm film;

    public JobChangeCanvas(JobChangeWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        view = host.Window.View;
        film = new WindowFilm(this, assets.Packs);
        Name = NodeName;
    }

    protected override bool HasLight => false;

    static NativePicture GroundOf(NativePictures p) => p.Part(Dialog, "ground", static (n, _) => n is null, 0, Transform2D.Identity, to: First - 3);
    static NativePicture WordsOf(NativePictures p) => p.Part(Dialog, "words", static (n, _) => n is null or TextField, 0, Transform2D.Identity, from: First, to: Last);
    static NativePicture RowOf(NativePictures p) => p.Part(Skill, "ground", static (n, _) => n is null, 0, Transform2D.Identity);
    /// <summary>A picture that has a frame for every job; null for a job it has none for.</summary>
    static NativePicture OfJob(NativePictures p, string symbol, int job)
        => p.Timeline(symbol).Labels.TryGetValue("_" + job.ToString(CultureInfo.InvariantCulture), out int f) ? p.Get(symbol, f) : null;

    public static void Ask(NativePictures p)
    {
        GroundOf(p); WordsOf(p); RowOf(p);
        foreach (string s in (string[])[Portrait, Stat, JobIcon])
            foreach (int f in p.Timeline(s).Labels.Values) p.Get(s, f);
        for (int f = 0; f < p.Timeline(Stars).Frames; f++) p.Get(Stars, f);
        foreach (string s in fields) Only(p, Dialog, s);
        Only(p, Skill, Name_); Only(p, Skill, Level);
        p.Get(Light, p.State(Light, "show").End);
        foreach (string s in (string[])[PortraitPart, StatPart, IconPart, StarsPart]) p.PlaceOf(Dialog, s);
    }

    /// <summary>The film that plays (checks).</summary>
    internal VideoPlayerNode Film => film.Player;

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, GroundOf(pics), Vector2.Zero);
        Put(Portrait, PortraitPart, view.Job);
        var words = WordsOf(pics);
        DrawPicture(back, words, Vector2.Zero);
        var stars = Of(StarsPart);
        foreach (var t in words.Texts)
        {
            string text = Words(t.Initial);
            DrawText(back, Unbroken(t, text), text, Vector2.Zero);
            // a long word pushes the stars to the right instead of running into them
            if (t.Rect.Position.Y > DifficultyY) stars.X = Math.Max(stars.X, t.Rect.Position.X + 2 + TextWidth(t, text) + StarGap);
        }
        Put(Stat, StatPart, view.Job); Put(JobIcon, IconPart, view.Job * JobChangeView.SymbolStep);
        if (view.Difficulty >= 0 && view.Difficulty < pics.Timeline(Stars).Frames) DrawPicture(back, pics.Get(Stars, view.Difficulty), stars);
        // the other name goes on where the main name ends
        PictureText main = Named(Only(pics, Dialog, fields[0]), fields[0]), other = Named(Only(pics, Dialog, fields[1]), fields[1]);
        DrawText(back, main, view.Main, Vector2.Zero);
        float behind = main.Rect.Position.X + 2 + TextWidth(main, view.Main) + NameGap;
        DrawText(back, other with { Rect = new Rect2(new Vector2(behind, other.Rect.Position.Y), other.Rect.Size) }, view.Sub, Vector2.Zero);
        foreach (var (field, html) in ((string, string)[])[(fields[2], view.Specific), (fields[3], view.History)])
            if (html.Length > 0) Lines(back, Named(Only(pics, Dialog, field), field), html, Vector2.Zero);

        var row = RowOf(pics);
        foreach (var s in view.Skills)
        {
            if (s.Place >= JobChangeWindow.Places) continue;
            var (x, y) = JobChangeWindow.SkillAt(s.Place);
            var at = At(x, y);
            DrawPicture(back, row, at);
            GroundIcon(new Rect2(at + iconIn.Position, iconIn.Size), s.Icon);
            Say(Name_, s.Name); Say(Level, s.Level);

            void Say(string field, string text) { var t = Named(Only(pics, Skill, field), field); DrawTextWithin(front, t, text, at, t.Rect.Size.X - 4); }
        }
        film.Show(Over, Box(JobChangeWindow.FilmX, JobChangeWindow.FilmY, JobChangeWindow.FilmWide, JobChangeWindow.FilmHigh), view.Film);

        void Put(string symbol, string part, int job) { if (OfJob(pics, symbol, job) is { } pic) DrawPicture(back, pic, Of(part)); }
        Vector2 Of(string part) => pics.PlaceOf(Dialog, part) ?? Vector2.Zero;
    }

    /// <summary>The field, wide enough for the longest word of the text: the movie's narrow ones break "Intelligence" into three lines. It grows away
    /// from the diagram: the left ones to the left, the right ones to the right, the ones above and below to both sides.</summary>
    PictureText Unbroken(PictureText t, string text)
    {
        if (t.Rect.Position.Y > DifficultyY) return t;
        float most = 0;
        foreach (string word in text.Split(' ')) most = Math.Max(most, TextWidth(t, word));
        float more = most + 5 - t.Rect.Size.X;
        if (more <= 0) return t;
        float part = t.Rect.Position.X < 100 ? 1 : t.Rect.Position.X < 200 ? 0.5f : 0;
        return t with { Rect = new Rect2(t.Rect.Position - new Vector2(more * part, 0), t.Rect.Size + new Vector2(more, 0)) };
    }

    protected override Face? FaceOf(in Place p)
        => (JobChangeSpot)p.Part == JobChangeSpot.Skill && StateOf(p.Hit) is ("over" or "down") ? new Face(Light) { State = "show", Off = new(3, 2) } : null;
}
