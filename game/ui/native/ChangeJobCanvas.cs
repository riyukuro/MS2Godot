using System.Globalization;
using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2Godot.Ui.Native;

/// <summary>The job advancement window drawn natively: the picture of <see cref="ChangeJobWindow"/>. What comes in is drawn once, each part into a
/// layer of its own that only moves and brightens.
/// <para>The ground and the portrait are 1920 and 1218 wide and there is one of each for every job, so only those of the job shown are read, by the
/// readers (<see cref="NativePictures.Later(string, Transform2D, float, Func{NativePictures, NativePicture[]}, out NativePicture[])"/>).</para></summary>
public sealed partial class ChangeJobCanvas : PlacedCanvas
{
    public const string Movie = "uichangejobdialog";
    const string Content = "UIChangeJobDialog_Content", GroundOfJob = "UIChangeJobDialog_fla.bg_bt_character_01_4", Portrait = "UIChangeJobDialog_fla.bg_character_5",
        JobIcon = "UIChangeJobDialog_fla.icon_chsel_mark_18", Slot = "UIChangeJobDialog_SkillSlot", Exit = "UIChangeJobDialog_Exit", CreateButton = "export_btn_lobby_main",
        ChangeWord = "$s_change_job_btn_change", ExitWord = "$s_change_job_btn_exit",
        GroundPart = "m_bg", PortraitPart = "m_jobImage", FilmPart = "m_movie", SlotsPart = "m_skillSlotContainer", IconPart = "m_jobIcon", NamePart = "m_jobName", SlotIcon = "icon";
    const int Rest = ChangeJobWindow.Rest, Slots = 2 * ChangeJobView.Across;
    /// <summary>In a slot: its shadow and the light that comes on under the skill.</summary>
    const int ShadowDepth = 1, LightDepth = 2;
    const float Everywhere = 16000;
    static readonly Color dim = new(0, 0, 0, .8f);
    static readonly Rect2 filmIn = Box(183, 527, 500, 312);
    static readonly StringName NodeName = "ChangeJobCanvas";
    static readonly string[] fields = [NamePart, "m_jobDesc", "m_skillDesc1", "m_skillDesc2"];

    /// <summary>One skill's slot: three layers that follow the clip's children.</summary>
    sealed class SlotLook
    {
        public DrawLayer Place;
        public LayerTrack Shadow, Light, Icon;
        public Part Film;
        public bool Drawn;
    }

    readonly ChangeJobView view;
    readonly ChangeJobWindow win;
    readonly WindowFilm film;
    readonly SlotLook[] slots = new SlotLook[Slots];
    DrawLayer root, low, slotRoot, high;
    LayerTrack ground, portrait;
    NativeSweep.Part slotsTrack, nameTrack;
    int shownFrame = -1, drawnJob = -1;
    bool groundThere, portraitThere, asked;

    public ChangeJobCanvas(ChangeJobWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        (win, view) = (host.Window, host.Window.View);
        win.Pictures = () => (asked, groundThere && portraitThere);
        film = new WindowFilm(this, assets.Packs);
        Name = NodeName;
    }

    protected override bool HasLight => false;

    /// <summary>A child of the band as it is when it has come in, at its place on the band.</summary>
    static NativePicture At(NativePictures p, string child) => p.Part(Content, child, (n, _) => n == child, Rest, Transform2D.Identity);
    /// <summary>The frame a job's picture is at. The last job's label lacks the line the others begin with, so the movie never finds it.</summary>
    static int? FrameOfJob(NativePictures p, string symbol, int job)
    {
        string id = job.ToString(CultureInfo.InvariantCulture);
        var labels = p.Timeline(symbol).Labels;
        return labels.TryGetValue("_" + id, out int f) || labels.TryGetValue(id, out f) ? f : null;
    }

    public static void Ask(NativePictures p)
    {
        p.Tracks(Content); p.Tracks(Slot);
        At(p, FilmPart);
        foreach (string s in fields) At(p, s);
        foreach (int f in p.Timeline(JobIcon).Labels.Values) p.Get(JobIcon, f);
        p.PlaceAt(Content, IconPart, Rest);
        Rests(p, CreateButton); Rests(p, Exit);
    }

    /// <summary>The film that plays (checks).</summary>
    internal VideoPlayerNode Film => film.Player;

    protected override void Make()
    {
        base.Make();
        root = NewLayer(inside: Back);
        var cover = NewLayer(inside: root);
        RenderingServer.CanvasItemAddRect(cover.Id, new Rect2(-Everywhere / 2, -Everywhere / 2, Everywhere, Everywhere), dim);
        var parts = pics.Tracks(Content).Parts;
        ground = new LayerTrack(NewLayer(inside: root), parts.Find(static t => t.Name == GroundPart));
        portrait = new LayerTrack(NewLayer(inside: root), parts.Find(static t => t.Name == PortraitPart));
        (slotsTrack, nameTrack) = (parts.Find(static t => t.Name == SlotsPart), parts.Find(static t => t.Name == NamePart));
        low = NewLayer(inside: root);
        slotRoot = NewLayer(inside: root);
        var of = pics.Tracks(Slot).Parts;
        NativeSweep.Part shadow = of.Find(static t => t.Depth == ShadowDepth), light = of.Find(static t => t.Depth == LightDepth), icon = of.Find(static t => t.Name == SlotIcon);
        for (int i = 0; i < Slots; i++)
        {
            var (x, y) = ChangeJobWindow.SkillAt(i);
            var place = NewLayer(inside: slotRoot);
            RenderingServer.CanvasItemSetTransform(place.Id, new Transform2D(0, new Vector2((float)x, (float)y)));
            RenderingServer.CanvasItemSetVisible(place.Id, false);
            var s = slots[i] = new SlotLook { Place = place, Shadow = new(NewLayer(inside: place), shadow), Light = new(NewLayer(true, place), light), Icon = new(NewLayer(inside: place), icon) };
            DrawPicture(s.Shadow.Layer, shadow.Pictures[0], Vector2.Zero);
            DrawPicture(s.Light.Layer, light.Pictures[0], Vector2.Zero);
            s.Film = NewPart(Slot, i, p => { s.Shadow.Show(p.Frame); s.Light.Show(p.Frame); s.Icon.Show(p.Frame); }, place);
        }
        high = NewLayer(inside: root);
    }

    public override void _EnterTree()
    {
        base._EnterTree();
        if (pics != null) pics.Came += Came;
    }

    public override void _ExitTree()
    {
        if (pics != null) pics.Came -= Came;
    }

    void Came()
    {
        if (asked && !(groundThere && portraitThere)) DrawJob();
    }

    /// <summary>The job's two large pictures, as soon as they are there.</summary>
    void DrawJob()
    {
        asked = true;
        if (!groundThere) groundThere = Put(ground, GroundOfJob);
        if (!portraitThere) portraitThere = Put(portrait, Portrait);

        bool Put(LayerTrack to, string symbol)
        {
            if (!OfJob(pics, symbol, view.Job, out var made)) return false;
            if (made.Length > 0) DrawPicture(to.Layer, made[0], Vector2.Zero);
            return true;
        }
    }

    static bool OfJob(NativePictures p, string symbol, int job, out NativePicture[] made) =>
        p.Later(symbol + job.ToString(CultureInfo.InvariantCulture), Transform2D.Identity, 0,
            q => FrameOfJob(q, symbol, job) is { } f && q.Get(symbol, f) is { } x ? [x] : [], out made);

    /// <summary>Has the readers bring a job's two large pictures: the menu offers the window, so it may open next.</summary>
    public static void BringJob(NativePictures p, int job)
    {
        OfJob(p, GroundOfJob, job, out _);
        OfJob(p, Portrait, job, out _);
    }

    /// <summary>The large pictures of all jobs at once (checks).</summary>
    internal static void EveryJob(NativePictures p)
    {
        foreach (string symbol in new[] { GroundOfJob, Portrait })
            foreach (int f in p.Timeline(symbol).Labels.Values) p.Get(symbol, f);
    }

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        RenderingServer.CanvasItemSetTransform(root.Id, new Transform2D(0, At(ChangeJobWindow.ContentX, 0)));
        if (drawnJob != view.Job)
        {
            drawnJob = view.Job;
            ground.Layer.Clear(); portrait.Layer.Clear();
            groundThere = portraitThere = false;
            DrawJob();
        }

        low.Clear();
        DrawPicture(low, At(pics, FilmPart), Vector2.Zero);
        film.Show(low, filmIn, view.Film);

        high.Clear();
        if (FrameOfJob(pics, JobIcon, view.Job) is { } sign && pics.PlaceAt(Content, IconPart, Rest) is { } at) DrawPicture(high, pics.Get(JobIcon, sign), at.At.Origin);
        for (int i = 0; i < fields.Length; i++)
        {
            string text = i switch { 0 => view.Name, 1 => view.Desc, 2 => view.First, _ => view.Second };
            if (text.Length == 0) continue;
            var t = At(pics, fields[i]).Texts[0];
            if (i == 0) DrawText(high, t, text, Vector2.Zero); else Lines(high, t, text, Vector2.Zero);
        }

        foreach (var s in slots) s.Drawn = false;
        foreach (var s in view.Skills)
        {
            slots[s.Place].Drawn = true;
            DrawIcon(slots[s.Place].Icon.Layer, new Rect2(Vector2.Zero, OwnSize), s.Icon);
        }
        foreach (var s in slots) RenderingServer.CanvasItemSetVisible(s.Place.Id, s.Drawn);
        shownFrame = -1;
        FillOwn(PlacedMarks.Own);
    }

    /// <summary>The frame of the entrance.</summary>
    protected override void FillOwn(PlacedMarks own)
    {
        int frame = Math.Min(Rest, (int)win.Frame);
        if (frame == shownFrame) return;
        shownFrame = frame;
        ground.Show(frame); portrait.Show(frame);
        RenderingServer.CanvasItemSetVisible(slotRoot.Id, slotsTrack.Frames[frame].Mul.A > 0);
        // the film, the texts and the buttons all come in alike
        var fade = new Color(1, 1, 1, nameTrack.Frames[frame].Mul.A);
        foreach (var l in (ReadOnlySpan<DrawLayer>)[low, high, ButtonLayer, Over]) RenderingServer.CanvasItemSetModulate(l.Id, fade);
    }

    protected override void FillMore(PlacedMarks m)
    {
        for (int i = 0; i < Slots; i++)
        {
            if (!slots[i].Drawn) continue;
            string state = StateOf(new PlaceHit((int)ChangeJobSpot.Skill, i));
            if (slots[i].Film.State != state) Show(slots[i].Film, state);
        }
    }

    protected override Face? FaceOf(in Place p) => (ChangeJobSpot)p.Part switch
    {
        ChangeJobSpot.Change => new(CreateButton, ChangeWord) { Off = new Vector2(-6, -5), Most = LobbyButtonRoom },
        ChangeJobSpot.Close => new(Exit, ExitWord),
        _ => null,
    };
}
