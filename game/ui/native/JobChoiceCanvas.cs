using System.Globalization;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The job page of the character creation drawn natively: the dark stage with its band, the jobs' tabs, and the shown job's
/// picture, sign, words and film at the places of <see cref="JobChoiceWindow"/>.</summary>
public sealed partial class JobChoiceCanvas : PlacedCanvas
{
    public const string Movie = "uicharactercreateselectdialog";
    const string Dark = "UICharacterCreateSelectDialog_fla.m_bg_innerblack_2", Content = "UICharacterCreateSelectDialog_content", Info = Content + "/m_jobInfo", Tab = "UICharacterCreateSelectDialog_tab_job",
        TabPicture = "UICharacterCreateSelectDialog_fla.tab_chsel_image_15", Portrait = "UICharacterCreateSelectDialog_fla.bg_characterimage_7", Sign = "export_job_icon_character_create_select",
        CreateButton = "export_btn_lobby_main", CornerButton = "export_icon_btn_lobby", BackSign = "UICharacterCreateSelectDialog_btn_icon_prev";
    /// <summary>The lights that play over the chosen tab, a child without a name.</summary>
    const string ChosenLight = Tab + "/@7,40";
    static readonly StringName NodeName = "JobChoiceCanvas";

    static readonly Func<string, string, bool> band = static (n, _) => n == "m_bg", words = static (n, _) => n is "m_name" or "m_desc" or "m_movieBg",
        tabFace = static (n, _) => n is not ("m_bg" or "m_event" or "m_name"), tabName = static (n, _) => n == "m_name", tabEvent = static (n, _) => n == "m_event";
    /// <summary>The movie's content is larger than its stage; where the parts of it stand on that.</summary>
    static readonly Vector2 contentAt = new(-240, -60), infoAt = new(263, 296), portraitAt = new(800, 106), cornerOff = new(-3, -2), signAt = new(24, 12), createOff = new(-6, -5);
    static readonly Color faint = new(1, 1, 1, 0.75f);
    /// <summary>The movie's change of the job: how long, and how far the picture comes in from the right.</summary>
    const double ChangeTime = 0.4;
    const float ChangeWay = 20;

    readonly JobChoiceWindow win;
    readonly WindowFilm film;
    DrawLayer ground, portrait, info, chosen;
    bool lit;
    int shown;
    double change = ChangeTime;

    public JobChoiceCanvas(JobChoiceWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        Name = NodeName;
        win = host.Window;
        film = new WindowFilm(this, assets.Packs);
    }

    protected override void Make()
    {
        // under the tabs and the buttons
        ground = NewLayer(); portrait = NewLayer(); info = NewLayer();
        base.Make();
        // over the chosen tab and under its name
        chosen = NewLayer(Over);
        RenderingServer.CanvasItemSetDrawBehindParent(chosen.Id, true);
    }

    /// <summary>Each part in a layer of its own: a mask of many pieces is the layer's that holds it.</summary>
    void DrawLight()
    {
        var clip = pics.Sweep(ChosenLight, stencils: true);
        foreach (var p in clip.Parts)
        {
            var under = chosen;
            if (p.Stencil != null) NativeSweep.FillStencil(under = NewLayer(chosen), p.Stencil);
            clip.Draw(NewLayer(under, p.Add), only: p);
        }
    }

    static NativePicture Shade(NativePictures p) => p.Get(Dark, p.State(Dark, "show").End);
    static NativePicture Band(NativePictures p) => p.Part(Content, "band", band, p.State(Content, "show").End, Transform2D.Identity);
    static NativePicture Words(NativePictures p) => p.Part(Info, "words", words, 0, Transform2D.Identity);
    static NativePicture TabText(NativePictures p) => p.Part(Tab, "name", tabName, 0, Transform2D.Identity);
    static NativePicture Event(NativePictures p) => p.Part(Tab, "event", tabEvent, 0, Transform2D.Identity);

    public static void Ask(NativePictures p)
    {
        Shade(p); Band(p); Words(p); TabText(p); Event(p);
        Rests(p, Tab, f => p.Part(Tab, "face", tabFace, f, Transform2D.Identity));
        foreach (string s in new[] { TabPicture, Portrait, Sign }) foreach (int f in p.Timeline(s).Labels.Values) p.Get(s, f);
        p.Get(BackSign);
        p.Sweep(ChosenLight, stencils: true);
        Rests(p, CreateButton);
        Rests(p, CornerButton);
    }

    /// <summary>The film's player, null before it plays (checks).</summary>
    internal VideoPlayerNode Film => film.Player;

    /// <summary>The point of the screen at the middle of a job's tab, for scripted clicks.</summary>
    internal Vector2 TabPoint(int job)
    {
        var (x, y) = win.TabAt(job);
        return GetGlobalTransformWithCanvas() * At(x + JobChoiceWindow.TabWidth / 2, y + JobChoiceWindow.TabHeight / 2);
    }

    protected override bool HasLight => false;

    /// <summary>The picture of a job, null where the game's files have none.</summary>
    NativePicture OfJob(string symbol, int job, bool off = false)
    {
        var labels = pics.Timeline(symbol).Labels;
        string label = "_" + (job * 10).ToString(CultureInfo.InvariantCulture);
        // the beginner that is off has the clip's first picture, under whichever name the game's files give it
        if (off && job == 1) return pics.Get(symbol, 0);
        return off && labels.TryGetValue(label + "_dis", out int f) || labels.TryGetValue(label, out f) ? pics.Get(symbol, f) : null;
    }

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        var view = win.View;
        ground.Clear(); portrait.Clear(); info.Clear();
        // the dark is made for a stage of 1920 x 1080 and here covers any; so does the band
        Stretched(ground, Shade(pics), Vector2.Zero, new Vector2((float)(win.Width / JobChoiceWindow.StageWidth), (float)(win.Height / JobChoiceWindow.StageHeight)));
        var (x, y) = win.Corner;
        var corner = At(x, y);
        float wide = (float)Math.Max(1, win.Width / 2400);
        Stretched(ground, Band(pics), new Vector2(wide > 1 ? 0 : corner.X + contentAt.X, corner.Y + contentAt.Y), new Vector2(wide, 1));

        var job = view.Job;
        if (job != null)
        {
            if (OfJob(Portrait, job.JobCode) is { } picture) DrawPicture(portrait, picture, corner + portraitAt);
            if (OfJob(Sign, job.JobCode) is { } sign) DrawPicture(info, sign, corner + infoAt);
            var text = Words(pics);
            DrawPicture(info, text, corner + infoAt);
            var name = Named(text, "m_name");
            DrawTextWithin(info, name, job.Name ?? "", corner + infoAt, name.Rect.Size.X - 4);
            DrawRich(info, Named(text, "m_desc").Inside, job.Desc, corner + infoAt, shrinks: true);
        }
        film.Show(info, Box(x + JobChoiceWindow.FilmX, y + JobChoiceWindow.FilmY, JobChoiceWindow.FilmWidth, JobChoiceWindow.FilmHeight), view.Film);
        if (shown != (job?.JobCode ?? 0))
        {
            if (shown != 0) change = 0;
            shown = job?.JobCode ?? 0;
        }
        PlaceChange();

        var label = Named(TabText(pics), "m_name");
        for (int i = 0; i < view.Jobs.Count; i++)
        {
            var j = view.Jobs[i];
            var (tabX, tabY) = win.TabAt(i);
            var at = At(tabX, tabY);
            if (OfJob(TabPicture, j.JobCode, !j.Enabled) is { } face) DrawPicture(back, face, at);
            DrawTextWithin(Over, label, j.Name ?? "", at, label.Rect.Size.X - 4);
            if (j.Event) DrawPicture(Over, Event(pics), at);
        }
        RenderingServer.CanvasItemSetVisible(chosen.Id, view.Chosen >= 0);
        if (view.Chosen >= 0)
        {
            var (litX, litY) = win.TabAt(view.Chosen);
            RenderingServer.CanvasItemSetTransform(chosen.Id, new Transform2D(0, At(litX, litY)));
            if (!lit) DrawLight();
            lit = true;
        }
        var (backX, backY) = win.BackAt;
        pics.Get(BackSign).Draw(Over.Id, At(backX, backY) + cornerOff + signAt, faint);
    }

    void Stretched(DrawLayer l, NativePicture p, Vector2 at, Vector2 by)
    {
        RenderingServer.CanvasItemAddSetTransform(l.Id, new Transform2D(0, by, 0, at));
        DrawPicture(l, p, Vector2.Zero);
        RenderingServer.CanvasItemAddSetTransform(l.Id, Transform2D.Identity);
    }

    protected override Face? FaceOf(in Place p) => (JobChoiceSpot)p.Part switch
    {
        JobChoiceSpot.Job => new(Tab) { Part = tabFace, Selected = p.Index == win.View.Chosen },
        JobChoiceSpot.Create => new(CreateButton, "$s_charcreateselect_btn_create_char") { Off = createOff },
        JobChoiceSpot.Back => new(CornerButton, "$s_charcreateselect_btn_prev") { Off = cornerOff, Middle = true },
        _ => null,
    };

    // ---- the change of the job: the renderer moves and fades two finished layers, nothing is drawn again

    protected override bool Moves => change < ChangeTime;
    protected override void Move(double delta)
    {
        change = Math.Min(ChangeTime, change + delta);
        PlaceChange();
    }

    void PlaceChange()
    {
        float rest = (float)Math.Pow(1 - change / ChangeTime, 2);
        RenderingServer.CanvasItemSetModulate(portrait.Id, new Color(1, 1, 1, 1 - rest));
        RenderingServer.CanvasItemSetModulate(info.Id, new Color(1, 1, 1, (float)(change / ChangeTime)));
        RenderingServer.CanvasItemSetTransform(portrait.Id, new Transform2D(0, new Vector2(ChangeWay * rest, 0)));
    }
}
