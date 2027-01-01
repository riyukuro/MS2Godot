using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The job advancement laid out for fingers: the job to come with its film, its text and the button left, the two rows of skills with
/// their words right. What it shows and sends is <see cref="ChangeJobView"/>'s, as for the window with a mouse; a tap on a skill tells about it.
/// The skills have no button beside them: whoever scrolls them cannot take the job by accident.</summary>
public sealed class PhoneChangeJobWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double JobWidth = 1040;
    const string IconOf = "uichangejobdialog#UIChangeJobDialog_fla.icon_chsel_mark_18@";
    const int IconWide = 79, IconHigh = 91, Jobs = 11, Columns = 2;

    /// <summary>The symbol's labels: "_101", "_201" and so on; the last job's lacks the line.</summary>
    static string IconFor(int job) => IconOf + (job / 100 < Jobs ? "_" : "") + Id(job) + ":all";
    static bool HasIcon(int job) => job % 100 == 1 && job / 100 is >= 1 and <= Jobs;
    public static readonly string[] Pictures = Enumerable.Range(1, Jobs).Select(n => IconFor(n * 100 + 1)).ToArray();

    readonly PhoneArea job, page;
    public PhoneArea About => job;
    public PhoneArea Page => page;
    public ChangeJobView View { get; } = new();
    public override WindowView Shown => View;

    public PhoneChangeJobWindow(PhoneKit kit) : base(kit)
    {
        int left = M.S(JobWidth);
        job = AddArea("job", Inside.X, left, true);
        page = AddArea("skills", Inside.X + left + M.Gap, Inside.W - left - M.Gap, true);
        View.Moved = MarkAll;
        Take(View);
    }

    public override void Start() { ComesByItself(); SetTitle(PhoneMarkup.Text(View.Name), null); MarkAll(); }

    protected override void Build(PhoneArea area) { if (area == job) BuildJob(); else if (area == page) BuildPage(); }

    PhoneRect film;
    public override (PhoneArea Area, PhoneRect Box, string Movie)? Film => View.Film.Length == 0 ? null : (job, film, View.Film);

    void BuildJob()
    {
        SetTitle(PhoneMarkup.Text(View.Name), null);
        var content = ContentOf(job);
        var foot = FootOf(job);
        int g = M.Gap, y = content.Y, high = M.S(110), wide = high * IconWide / IconHigh, x = content.X + g;
        if (HasIcon(View.Job))
        {
            var box = new PhoneRect(x, y, wide, high);
            var p = new PhonePart { Name = "job icon", Kind = PhoneKind.Picture, Box = box };
            p.Icons.Add(new PhoneIcon(IconFor(View.Job), box));
            job.Parts.Add(p);
            x += wide + g;
        }
        job.Parts.Add(Kit.Text("name", PhoneMarkup.Text(View.Name), M.S(54), PhoneKit.Gold, x, y + high / 2, width: content.Right - g - x));
        y += high + g;

        if (View.Film.Length > 0)
        {       // the film leaves the text three lines, as long as it stays one to look at
            int room = Math.Max(content.H * 2 / 5, content.Bottom - y - g - 3 * Pitch), across = Math.Min(content.W, room * 16 / 9), tall = across * 9 / 16;
            film = new PhoneRect(content.X + (content.W - across) / 2, y, across, tall);
            job.Parts.Add(new PhonePart { Name = "movie", Kind = PhoneKind.Picture, Look = PhoneLook.Field, Box = film });
            y = film.Bottom + g;
        }
        Sheet.Clear();
        Sheet.Lines.AddRange(PhoneMarkup.Plain(View.Desc, PhoneKit.White, PhoneLineKind.Main));
        job.List.Clear();
        SheetLines(job, Sheet, content with { Y = y, H = content.Bottom - y });
        job.Parts.Add(Kit.Button("change", foot, T("$s_change_job_btn_change"), () => View.Press(), PhoneLook.Yellow, size: M.S(56), row: "foot"));
    }

    /// <summary>The height of a line of words.</summary>
    int Pitch => Math.Max(M.S(60), M.Text(60));

    /// <summary>
    /// The two groups of skills, each under its words. Both stand on the page at once where cards a thumb can press leave them the room. Where they do
    /// not, the list stops at whole rows of cards, and the words over a group fill whole ones too, at their lower end beside the cards they
    /// belong to: so nothing is cut where it comes to rest.
    /// </summary>
    void BuildPage()
    {
        var content = ContentOf(page);
        content = content with { H = FootOf(page).Y + M.Foot - content.Y };       // it has no button of its own
        int g = M.Gap, pitch = Pitch, across = (content.W - (Columns - 1) * g) / Columns, apart = M.S(40), least = Math.Max(M.S(112), M.Tap);
        var groups = new[] { Group("first", View.First, 0), Group("second", View.Second, ChangeJobView.Across) };
        int cards = groups.Sum(w => w.Rows), words = groups.Sum(w => w.Said.Count) * pitch;
        int row = Math.Min(Math.Max(least, M.S(168)), (content.H + g - words - apart) / Math.Max(1, cards) - g) + g;
        bool whole = row >= least + g;
        if (!whole) row = (least + g + pitch - 1) / pitch * pitch;       // whole lines to a row, so words over several rows stay as close as elsewhere
        int high = row - g, each = Math.Max(1, row / pitch), pic = Math.Min(high - 2 * M.S(12), M.S(140)), y = 0;
        var list = page.List;
        list.Clear();
        list.Rim = M.Rim;
        list.View = whole ? content : content with { H = Math.Max(1, (content.H + g) / row) * row - g };
        list.Row = row;
        foreach (var (name, said, skills, rows) in groups)
        {
            if (whole) y += (y > 0 ? apart : 0) + said.Count * pitch;
            else y += (said.Count + each - 1) / each * row;
            for (int i = 0; i < said.Count; i++)
            {
                int up = said.Count - 1 - i;       // from the cards: as many lines to a row as it holds whole ones
                list.Parts.Add(Kit.Line(name + " " + Id(i), said[i], M.Text(40), g, y - (up + 1) * pitch, whole ? pitch : pitch - g));
            }
            for (int n = 0; n < skills.Count; n++)
            {
                var s = skills[n];
                var b = new PhoneRect(n % Columns * (across + g), y + n / Columns * row, across, high);
                var p = Card("skill " + Id(s.Place), b, () => Tell(s));
                p.Hold = () => Tell(s);
                p.Icons.Add(new PhoneIcon(s.Icon, new PhoneRect(b.X + g, b.Y + (high - pic) / 2, pic, pic), PhoneKit.White));
                int x = b.X + 2 * g + pic;
                Kit.Put(p, PhoneMarkup.Text(s.Name), M.S(38), PhoneKit.White, x, b.Y + high / 2, b.Right - g - x, cut: true);
                list.Parts.Add(p);
            }
            y += rows * row;
        }
        list.Content = Math.Max(0, y - g);
        Barred(page);

        (string Name, List<PhoneRun[]> Said, List<PreviewSkill> Skills, int Rows) Group(string name, string words, int from)
        {
            var said = PhoneMarkup.Plain(words, PhoneKit.White, PhoneLineKind.Main).SelectMany(line => Kit.Wrap(line.Runs, M.Text(40), content.W - 2 * g)).ToList();
            var skills = View.Skills.Where(s => s.Place >= from && s.Place < from + ChangeJobView.Across).ToList();
            return (name, said, skills, (skills.Count + Columns - 1) / Columns);
        }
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
