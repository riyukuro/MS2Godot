using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The preview of a job laid out for fingers: the job, what it is good at and its texts left, its film and its skills right.
/// What it shows is <see cref="JobChangeView"/>'s, as for the window with a mouse; a tap on a skill tells about it.</summary>
public sealed class PhoneJobChangeWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double JobWidth = 1040;
    const string Movie = "uijobchangedialog#", IconOf = "commonjobicon#export_job_icon_main@_", ShapeOf = Movie + "UIJobChangeDialog_fla.mc_stat_4@_",
        Axes = Movie + "jobchange_body/@5,0", StarsOf = Movie + "UIJobChangeDialog_fla.icon_control_level_5@";
    const int StarsWide = 96, StarsHigh = 19, Hardest = 5;

    /// <summary>Where a job's shape lies on the axes: the picture of a frame alone ends where the shape does. The movie's own layout:
    /// the axes at (91, 304), the shapes in a clip at (88, 301).</summary>
    static readonly Dictionary<int, PhoneRect> shapes = new()
    {
        [10] = new(25, 12, 92, 100), [20] = new(24, -3, 69, 105), [30] = new(-3, 28, 124, 78), [40] = new(11, 37, 92, 70),
        [50] = new(-3, 27, 122, 80), [60] = new(19, 11, 89, 109), [80] = new(15, 38, 86, 97), [70] = new(7, 33, 75, 102),
    };
    const int AxesWide = 117, AxesHigh = 133;

    public static readonly string[] Pictures =
        [Axes, .. shapes.Keys.SelectMany(job => new[] { IconOf + Id(job * JobChangeView.SymbolStep), ShapeOf + Id(job) + ":all" }), .. Enumerable.Range(0, Hardest + 1).Select(n => StarsOf + Id(n) + ":all")];

    readonly PhoneArea job, page;
    public PhoneArea About => job;
    public PhoneArea Page => page;
    public JobChangeView View { get; } = new();
    public override WindowView Shown => View;

    public PhoneJobChangeWindow(PhoneKit kit) : base(kit)
    {
        int left = M.S(JobWidth);
        job = AddArea("job", Inside.X, left, true);
        page = AddArea("skills", Inside.X + left + M.Gap, Inside.W - left - M.Gap, true);
        View.Moved = MarkAll;
        Take(View);
    }

    public override void Start() { ComesByItself(); SetTitle(PhoneMarkup.Text(View.Main), null); MarkAll(); }

    protected override void Build(PhoneArea area) { if (area == job) BuildJob(); else if (area == page) BuildPage(); }

    /// <summary>The page has no button of its own: it goes down to where they would end.</summary>
    PhoneRect Whole(PhoneArea area) { var content = ContentOf(area); return content with { H = FootOf(area).Y + M.Foot - content.Y }; }

    PhonePart Picture(string name, string picture, PhoneRect box)
    {
        var p = new PhonePart { Name = name, Kind = PhoneKind.Picture, Box = box };
        p.Icons.Add(new PhoneIcon(picture, box));
        return p;
    }

    void BuildJob()
    {
        SetTitle(PhoneMarkup.Text(View.Main), null);
        var content = Whole(job);
        int g = M.Gap, y = content.Y, icon = M.S(110), middle = y + icon / 2, x = content.X + g;
        if (shapes.ContainsKey(View.Job)) job.Parts.Add(Picture("job icon", IconOf + Id(View.Job * JobChangeView.SymbolStep), new PhoneRect(x, y, icon, icon)));
        x += icon + g;
        int room = content.Right - g - x, name = M.S(54), under = M.S(38);
        job.Parts.Add(Kit.Text("name", PhoneMarkup.Text(View.Main), name, PhoneKit.Gold, x, middle - PhoneKit.LinePitch(under) / 2, width: room));
        job.Parts.Add(Kit.Text("sub name", PhoneMarkup.Text(View.Sub), under, PhoneKit.White, x, middle + PhoneKit.LinePitch(name) / 2, width: room));
        y += icon + 2 * g;

        // the diagram with its six words around it, and beside it how hard the job is
        int word = M.S(34), line = PhoneKit.LinePitch(word), high = M.S(290), wide = high * AxesWide / AxesHigh, side = Room("dex", "int"), left = content.X + side, top = y + line + g;
        var axes = new PhoneRect(left, top, wide, high);
        job.Parts.Add(Picture("axes", Axes, axes));
        if (shapes.TryGetValue(View.Job, out var s))
            job.Parts.Add(Picture("shape", ShapeOf + Id(View.Job) + ":all", new PhoneRect(left + s.X * wide / AxesWide, top + s.Y * wide / AxesWide, s.W * wide / AxesWide, s.H * wide / AxesWide)));
        Word("str", axes.X + wide / 2, top - g - line / 2, PhoneAlign.Middle);
        Word("luck", axes.X + wide / 2, axes.Bottom + g + line / 2, PhoneAlign.Middle);
        Word("dex", left - g, top + high / 4, PhoneAlign.Right);
        Word("int", left - g, top + high * 3 / 4, PhoneAlign.Right);
        Word("range", axes.Right + g, top + high / 4, PhoneAlign.Left);
        Word("def", axes.Right + g, top + high * 3 / 4, PhoneAlign.Left);

        x = axes.Right + Room("range", "def") + g;
        room = content.Right - g - x;
        if (View.Difficulty is >= 0 and <= Hardest)
        {
            int size = M.S(40), pitch = PhoneKit.LinePitch(size), starsWide = Math.Min(room, M.S(300)), starsHigh = starsWide * StarsHigh / StarsWide, at = top + (high - pitch - g - starsHigh) / 2;
            job.Parts.Add(Kit.Text("difficulty", T("$s_jobchange_difficulty"), size, Soft, x, at + pitch / 2, width: room));
            job.Parts.Add(Picture("stars", StarsOf + Id(View.Difficulty) + ":all", new PhoneRect(x, at + pitch + g, starsWide, starsHigh)));
        }
        y = axes.Bottom + line + 2 * g;

        Sheet.Clear();
        Sheet.Lines.AddRange(PhoneMarkup.Plain(View.Specific, PhoneKit.White, PhoneLineKind.Main));
        Sheet.Lines.AddRange(PhoneMarkup.Plain(View.History, Soft, PhoneLineKind.Main));
        job.List.Clear();
        SheetLines(job, Sheet, content with { Y = y, H = content.Bottom - y });

        // the words at the sides take what the longer one of each side needs
        int Room(string one, string other) => Math.Min(content.W / 3, (int)Math.Ceiling(Math.Max(Kit.Width(T("$s_jobchange_" + one), word), Kit.Width(T("$s_jobchange_" + other), word))) + 3 * g);
        void Word(string key, int x, int middle, PhoneAlign align) => job.Parts.Add(Kit.Text("word " + key, T("$s_jobchange_" + key), word, Soft, x, middle, align, content.W / 3));
    }

    PhoneRect film;
    public override (PhoneArea Area, PhoneRect Box, string Movie)? Film => View.Film.Length == 0 ? null : (page, film, View.Film);

    const int Columns = 2;
    void BuildPage()
    {
        var content = Whole(page);
        int g = M.Gap, card = Math.Max(M.S(112), M.Tap), head = M.S(64), y = content.Y;
        int rows = Math.Max(1, (JobChangeWindow.Places + Columns - 1) / Columns);
        if (View.Film.Length > 0)
        {       // the film leaves the skills their room, as long as it stays one to look at
            int room = Math.Max(content.H * 2 / 5, content.H - head - 2 * g - rows * (card + g) + g), wide = Math.Min(content.W, room * 16 / 9), tall = wide * 9 / 16;
            film = new PhoneRect(content.X + (content.W - wide) / 2, y, wide, tall);
            page.Parts.Add(new PhonePart { Name = "movie", Kind = PhoneKind.Picture, Look = PhoneLook.Field, Box = film });
            y = film.Bottom + g;
        }
        page.Parts.Add(Kit.Text("skills", T("$s_jobchange_mainskill"), M.S(42), PhoneKit.Gold, content.X + g, y + head / 2, width: content.W - 2 * g));
        y += head + g;
        var view = content with { Y = y, H = content.Bottom - y };
        int high = Rows(page.List, view, card, (View.Skills.Count + Columns - 1) / Columns), across = (view.W - (Columns - 1) * g) / Columns, pic = high - 2 * M.S(12);
        for (int i = 0; i < View.Skills.Count; i++)
        {
            var s = View.Skills[i];
            var p = Card("skill " + Id(i), new PhoneRect(i % Columns * (across + g), i / Columns * page.List.Row, across, high), () => Tell(s));
            p.Hold = () => Tell(s);
            var b = p.Box;
            p.Icons.Add(new PhoneIcon(s.Icon, new PhoneRect(b.X + g, b.Y + (high - pic) / 2, pic, pic), PhoneKit.White));
            int x = b.X + 2 * g + pic, room = b.Right - g - x;
            Kit.Put(p, PhoneMarkup.Text(s.Name), M.S(38), PhoneKit.White, x, b.Y + high * 32 / 100, room, cut: true);
            Kit.Put(p, PhoneMarkup.Text(s.Level), M.S(34), Soft, x, b.Y + high * 72 / 100, room, cut: true);
            page.List.Parts.Add(p);
        }
        Barred(page);
    }

    void Tell(PreviewSkill s)
    {
        if (View.TipOfSkill(s.Place) is not IReadOnlyDictionary<string, object> tip) return;
        Sheet.Clear();
        SkillSheet.Fill(Sheet, s.Name, tip);
        Sheet.Slot = 0;
        ShowSheet(job, p => p.Icons.Add(new PhoneIcon(s.Icon, p.Box.Less(M.S(10)))));
    }
}
