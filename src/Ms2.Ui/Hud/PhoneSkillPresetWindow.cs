using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The ready ways to spend the skill points laid out for fingers: a card for each with what it is for, which a mouse reads in a
/// tooltip.</summary>
public sealed class PhoneSkillPresetWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;

    readonly PhoneArea list;
    public PhoneArea List => list;
    public SkillPresetView View { get; }
    public override WindowView Shown => View;

    public PhoneSkillPresetWindow(PhoneKit kit, SkillPresetView view) : base(kit)
    {
        View = view;
        list = AddArea("presets", Inside.X, Inside.W, true);
        view.Moved = () => Mark(list);
        Take(view);
    }

    public override void Start()
    {
        SetTitle(T(SkillPresetView.TitleLabel), null);
        MarkAll();
    }

    protected override void Build(PhoneArea area)
    {
        if (area != list) return;
        int g = M.Gap, size = M.S(38), pitch = PhoneKit.LinePitch(size), head = M.S(76), count = View.Presets.Count;
        var content = ContentOf(list);
        var abouts = new List<PhoneRun[]>[count];
        int least = M.Tap;
        for (int i = 0; i < count; i++)
        {
            abouts[i] = View.Presets[i].About.Length > 0 ? Kit.Wrap([new(PhoneMarkup.Text(View.Presets[i].About), Soft)], size, content.W - 6 * g) : [];
            least = Math.Max(least, head + abouts[i].Count * pitch + 3 * g);
        }
        var l = list.List;
        int high = Rows(l, content, least, count);
        for (int i = 0; i < count; i++)
        {
            int n = i, lines = abouts[i].Count, y = i * l.Row + (high - head - lines * pitch) / 2;
            var p = Card("preset " + Id(i), new PhoneRect(0, i * l.Row, content.W, high), () => View.Choose(n));
            Kit.Put(p, View.Presets[i].Name, M.S(48), PhoneKit.Gold, 3 * g, y + head / 2, content.W - 6 * g, cut: true);
            l.Parts.Add(p);
            for (int k = 0; k < lines; k++) l.Parts.Add(Kit.Line("about " + Id(i) + " " + Id(k), abouts[i][k], size, 3 * g, y + head + k * pitch, pitch));
        }
        Barred(list);
    }
}
