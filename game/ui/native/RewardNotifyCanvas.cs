using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The toasts over the middle of the lower edge (an item, experience, a trophy, a skill, a catch, a stamp ...), drawn from
/// <see cref="NativeRewardNotify"/> with the player's own movie file. A kind's layers are made with its first toast and used again
/// by the next; a toast is drawn once, then only its layers move and fade.
/// </summary>
public sealed partial class RewardNotifyCanvas : NativeWindowCanvas
{
    public const string Movie = "uirewardnotify";
    static readonly StringName NodeName = "RewardNotify";
    const string Clip = "UIRewardNotify_", Button = "export_btn_type_b_156", ButtonHole = "m_levelUp", ButtonText = "$s_reward_notify_skilllevel_up";
    const string Rank = "export_slot_rank_0", Piece = "export_common_icon_piece", Trophy = "$s_achieve_heroTrophy", GreatTrophy = "$s_achieve_greatAchieve";
    const string Title = "title/textField", Line = "title/type", GradeHole = "icon/gradeLayer", TagHole = "icon/tagLayer";
    const int FirstRank = 2, LastRank = 6, TurnedSkill = 1000;
    /// <summary>The frame the button has its words from.</summary>
    const int ButtonSaid = 9;
    /// <summary>The fireworks of a big fish are this much larger than their clip.</summary>
    const float SplashSize = 1.2f;
    /// <summary>An item's icon stands in the middle of this square, the others at their layer's corner.</summary>
    const float IconSize = 60;
    static readonly Vector2 PieceAt = new(42, 3);
    static readonly string[] Buttons = ["up", "over", "down"];

    /// <summary>What a kind of toast has: the layers of its icon, and what the canvas has a say about.</summary>
    sealed record Look(string[] Icons, NoticeFilm.Rules Rules, bool Centred = false);

    static readonly Look ItemLook = new(["icon/iconLayer"], new() { Holes = [GradeHole, "icon/iconLayer", TagHole], Loops = ["icon/effectLayer"] }, true);
    static readonly Look SkillLook = new(["skillIcon1/iconLayer", "skillIcon2/iconLayer"], new()
    {
        Holes = ["skillIcon1/iconLayer", "skillIcon2/iconLayer"], States = ["skillEffect1", "skillEffect2", "skillEffect3", "skillEffect4"],
    });
    static readonly Look PlainLook = new([], NoticeFilm.Rules.None);
    static readonly string[] FishIcons = ["fishIcon1/iconLayer", "fishIcon2/iconLayer", "fishIcon3/iconLayer"], CouponIcons = ["itemIcon1/iconLayer", "itemIcon2/iconLayer", "itemIcon3/iconLayer"];

    static readonly Dictionary<string, Look> Looks = new()
    {
        ["icon"] = ItemLook,
        ["exp"] = ItemLook,
        ["achieve"] = new(["icon/iconLayer"], new() { Holes = ["icon/iconLayer"], Loops = ["@26"] }),
        ["learn_skill"] = SkillLook,
        [NativeRewardNotify.SkillMessage] = SkillLook,
        [NativeRewardNotify.LevelUp] = new([], new() { Holes = [ButtonHole], States = ["skillEffect1"], Loops = ["@19"] }),
        ["merat"] = PlainLook,
        ["merat_red"] = PlainLook,
        ["fishing_success"] = new(FishIcons, new() { Holes = FishIcons, States = ["fishIcon1/medal", "fishIcon2/medal", "fishIcon3/medal"] }),
        ["fishing_fail"] = new(FishIcons[..1], new() { Holes = FishIcons[..1], States = ["fishIcon1/medal"] }),
        ["stamp"] = new([], new() { States = ["bg", "stamp", "stampEff"] }),
        ["cashCoupon"] = new(CouponIcons, new() { Holes = CouponIcons }),
        [NativeRewardNotify.BoxOpen] = PlainLook,
        [NativeRewardNotify.BigFish] = PlainLook,
    };

    sealed class Sheet
    {
        public string Type;
        public Look Look;
        public DrawLayer Under;
        public NoticeFilm Film;
        public NoticeFilm.Words Title, Line;
        public Part Button;
        public RewardToast Toast;
        public int Version;
        public string Late;
    }

    readonly NativeRewardNotify part;
    readonly Dictionary<string, Sheet> sheets = new();
    readonly Action<NoticeFilm.Words, Color?> write;
    Sheet up, splash;
    double waited;
    int iconsRead;
    bool buttonSaid;
    /// <summary>The line over a title grows upwards with the text size: downwards it would run into the title.</summary>
    float lineLift;
    const double LateStep = 0.5;
    /// <summary>The smallest letters of a phone, as a part of the least height a finger needs.</summary>
    const double LeastLetters = 1.7 / 7;
    /// <summary>The edge of the button its label keeps off, in units.</summary>
    const float Rim = 2;
    double labelReach;
    readonly Dictionary<PaintStyle, (float Grown, PaintStyle Style)> labelStyles = new();

    public RewardNotifyCanvas(NativeRewardNotify part, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, part, assets, art, image, missing)
    {
        this.part = part;
        // the movie cuts a title wider than its field in the middle of a letter: some items' names are that long
        write = (w, _) =>
        {
            float lift = 0;
            if (w == up.Line) lineLift = lift = HighOf(w.Field, StyleOf(w.Field)) - HighOf(w.Field, w.Field.Style);
            DrawRich(w.Layer, Roomy(w.Field), w.Text, new(0, -lift), shrinks: true);
        };
        Name = NodeName;
    }

    protected override bool GrowsByWrapping(PictureText t) => t.Style.Wrap;

    /// <summary>All the pictures of the toasts.</summary>
    public static void Ask(NativePictures pics)
    {
        foreach (var (type, look) in Looks) NoticeFilm.Ask(pics, Clip + type, look.Rules);
        foreach (string state in Buttons)
            for (var (f, end) = pics.State(Button, state); f <= end; f++) pics.Get(Button, f);
        for (int grade = FirstRank; grade <= LastRank; grade++) pics.Get(Rank + grade, 0);
        pics.Get(Piece, 0);
    }

    protected override void Make() { }

    protected override void Fill()
    {
        var toast = part.Shown;
        bool anew = part.TakeAnew();
        if (anew) foreach (var s in sheets.Values) s.Film.Renew();
        if (up != null && up.Toast != toast) Put(ref up, null, null);
        if (splash != null && splash.Toast != toast) Put(ref splash, null, null);
        if (toast != null)
        {
            if (up == null)
            {
                Put(ref up, toast.Type, toast);
                Dress(up);
                if (toast.BigFish) Put(ref splash, NativeRewardNotify.BigFish, toast);
            }
            if (up.Version != toast.Version)
            {
                up.Version = toast.Version;
                up.Title?.Say(toast.Text);
                part.TitleWidth = WidthOf(up.Title);
            }
            if (up.Button != null)
            {
                bool said = toast.Frame >= ButtonSaid;
                if (anew || said != buttonSaid || labelReach != part.Reach) (up.Button.State, buttonSaid) = (null, said);
                if (up.Button.State != ButtonState) Show(up.Button, ButtonState);
            }
            up.Film.Show(toast.Frame, toast.Clock);
            up.Film.Write(write);
            splash?.Film.Show(Math.Min(toast.Frame, splash.Film.Frames - 1));
        }
        part.Drawn();
    }

    double WidthOf(NoticeFilm.Words title)
    {
        if (title == null || title.Text.Length == 0) return 0;
        var field = Roomy(title.Field);
        return Math.Min(BlockOf(field, title.Text).Width * field.Scale.X, field.Rect.Size.X);
    }

    float HighOf(PictureText t, PaintStyle style) => style.Size * assets.LineRatios(style.FontClass).Height * t.Scale.Y;

    /// <summary>For checks: the room between the line over the title and the title, in units, and what it is at the plain text size.</summary>
    public (float Now, float Plain)? LineGap
    {
        get
        {
            if (up is not { Line: { Text.Length: > 0 } line, Title: { } title }) return null;
            float room = title.Field.Rect.Position.Y - line.Field.Rect.Position.Y;
            return (room + lineLift - HighOf(line.Field, StyleOf(line.Field)), room - HighOf(line.Field, line.Field.Style));
        }
    }

    string ButtonState => part.Held ? "down" : part.Hovered ? "over" : "up";

    void Put(ref Sheet slot, string type, RewardToast toast)
    {
        if (slot != null)
        {
            RenderingServer.CanvasItemSetVisible(slot.Under.Id, false);
            (slot.Toast, slot.Late) = (null, null);
        }
        if (toast == null) { slot = null; return; }
        if (!sheets.TryGetValue(type, out slot)) sheets[type] = slot = NewSheet(type);
        (slot.Toast, slot.Version) = (toast, -1);
        RenderingServer.CanvasItemSetVisible(slot.Under.Id, true);
    }

    Sheet NewSheet(string type)
    {
        var sheet = new Sheet { Type = type, Look = Looks[type], Under = NewLayer() };
        if (type == NativeRewardNotify.BigFish) Put(sheet.Under, Transform2D.Identity.Scaled(new Vector2(SplashSize, SplashSize)));
        sheet.Film = new NoticeFilm(this, pics, sheet.Under, Clip + type, sheet.Look.Rules);
        (sheet.Title, sheet.Line) = (sheet.Film.Text(Title), sheet.Film.Text(Line));
        if (sheet.Film.Hole(ButtonHole) is { } hole) sheet.Button = NewPart(Button, 0, DrawButton, hole);
        return sheet;
    }

    // ---- what a toast has of its own

    void Dress(Sheet sheet)
    {
        var (toast, film) = (sheet.Toast, sheet.Film);
        sheet.Button?.State = null;
        // the line over a catch says its size; over a miss it stays empty
        sheet.Line?.Say(sheet.Type switch { "achieve" => assets.Str(toast.Emblem ? GreatTrophy : Trophy), "fishing_success" => toast.Size, _ => "" });
        DrawIcon(sheet);
        if (film.Hole(GradeHole) is { } grade)
        {
            grade.Clear();
            if (toast.Grade is >= FirstRank and <= LastRank) DrawPicture(grade, pics.Get(Rank + toast.Grade, 0), Vector2.Zero);
            var tag = film.Hole(TagHole);
            tag.Clear();
            if (toast.Piece) DrawPicture(tag, pics.Get(Piece, 0), PieceAt);
        }
        switch (sheet.Type)
        {
            case "learn_skill" or NativeRewardNotify.SkillMessage or NativeRewardNotify.LevelUp:
                string state = toast.SkillType == 1 ? "passive" : "active";
                foreach (string name in sheet.Look.Rules.States) film.Pose(name, name == "skillEffect2" && toast.SkillType == TurnedSkill ? "lapenshard" : state);
                break;
            case "fishing_success" or "fishing_fail":
                foreach (string name in sheet.Look.Rules.States) film.Pose(name, "_" + Math.Clamp(toast.Medal, 0, 3));
                break;
            case "stamp":
                string plain = toast.Special ? "special" : "normal", tagged = plain + "_" + toast.Tag;
                foreach (string name in sheet.Look.Rules.States) film.Pose(name, toast.Tag.Length > 0 && film.Has(name, tagged) ? tagged : plain);
                break;
        }
    }

    void DrawIcon(Sheet sheet)
    {
        sheet.Late = null;
        foreach (string name in sheet.Look.Icons) sheet.Film.Hole(name).Clear();
        string path = sheet.Toast.Icon;
        if (sheet.Look.Icons.Length == 0 || string.IsNullOrEmpty(path)) return;
        iconsRead = assets.ImagesRead;      // before it is asked for: one that finishes meanwhile is seen in the next frame
        bool ready = assets.ImageReady(As3View.PackImage(path));
        if (!ready || image(path) is not { } tex)
        {
            if (ready && !IsDownload(path)) return;
            sheet.Late = path;
            Wake();
            return;
        }
        var size = tex.GetSize();
        var at = sheet.Look.Centred ? (new Vector2(IconSize, IconSize) - size) / 2 : Vector2.Zero;
        foreach (string name in sheet.Look.Icons)
        {
            var layer = sheet.Film.Hole(name);
            layer.Pages.Add(tex);
            RenderingServer.CanvasItemAddTextureRect(layer.Id, new Rect2(at, size), tex.GetRid());
        }
    }

    void DrawButton(Part p)
    {
        var picture = pics.Get(Button, p.Frame);
        DrawPicture(p.Layer, picture, Vector2.Zero);
        labelReach = part.Reach;
        if (!buttonSaid) return;
        foreach (var t in picture.Texts)
            if (LabelOf(t) is { } large) DrawRich(p.Layer, large, Plain(assets.Str(ButtonText)), Vector2.Zero, middle: true, shrinks: true, freely: true);
            else DrawText(p.Layer, t, assets.Str(ButtonText), Vector2.Zero);
    }

    /// <summary>The label's field over the whole face of the button, where it may take two rows: for letters too small for a phone and,
    /// with larger text, for words wider than their own field, which would stay as small as before. Null: the field is enough.</summary>
    PictureText LabelOf(PictureText t)
    {
        float plain = t.Style.Size * t.Scale.Y, least = (float)(part.Reach * LeastLetters), drawn = InField(t);
        if (drawn >= least - .01f && (!LargeText || drawn >= StyleOf(t).Size * t.Scale.Y - .01f)) return null;
        var face = new Rect2(Rim, Rim, (float)NativeRewardNotify.Button.W - 2 * Rim, (float)NativeRewardNotify.Button.H - 2 * Rim);
        float grown = Math.Max(1, least / plain);
        if (!labelStyles.TryGetValue(t.Style, out var kept) || kept.Grown != grown)
            labelStyles[t.Style] = kept = (grown, t.Style.Wrapped().OfLines().Sized(t.Style.Grown * grown));
        return t with { Rect = face, Style = kept.Style };
    }

    /// <summary>The size of the label's letters in its own field, where a line that is too wide is drawn smaller.</summary>
    float InField(PictureText t)
    {
        float wide = TextWidth(t, assets.Str(ButtonText)), room = TextPainter.TextRect(t.Rect, t.Scale).Size.X;
        return StyleOf(t).Size * t.Scale.Y * (wide > room ? room / wide : 1);
    }

    /// <summary>For checks: the size of the label's letters, in units, 0 without a button.</summary>
    public float LabelLetters => up?.Button is not { } b || pics.Get(Button, b.Frame).Texts is not [var t, ..] ? 0
        : LabelOf(t) is { } large ? StyleOf(large).Size * t.Scale.Y * LaidOut(large, Plain(assets.Str(ButtonText)), true, true).Size
        : InField(t);

    protected override bool Moves => up?.Late != null;

    protected override void Move(double delta)
    {
        // a picture of the game's files: when the readers have finished one; a player's own from the server: twice a second
        if ((waited += delta) < LateStep && iconsRead == assets.ImagesRead) return;
        waited = 0;
        if (up?.Late != null) DrawIcon(up);
    }
}
