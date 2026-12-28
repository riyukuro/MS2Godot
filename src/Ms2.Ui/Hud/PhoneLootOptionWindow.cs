using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>What is picked up by itself laid out for fingers: a switch for each kind, and beside them from which grade on equipment is
/// taken.</summary>
public sealed class PhoneLootOptionWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double SwitchLeast = 560;

    readonly PhoneArea kinds, grades;
    public PhoneArea Kinds => kinds;
    public PhoneArea Grades => grades;
    public LootOptionView View { get; }
    public override WindowView Shown => View;

    public PhoneLootOptionWindow(PhoneKit kit, LootOptionView view) : base(kit)
    {
        View = view;
        int wide = (Inside.W - M.Gap) * 3 / 5;
        kinds = AddArea("kinds", Inside.X, wide, true);
        grades = AddArea("grades", Inside.X + wide + M.Gap, Inside.W - wide - M.Gap, true);
        view.Moved = () => { Mark(kinds); Mark(grades); };
        Take(view);
    }

    public override void Start()
    {
        SetTitle(T(LootOptionView.TitleLabel), null);
        MarkAll();
    }

    protected override void Build(PhoneArea area)
    {
        if (area == kinds) BuildKinds(); else if (area == grades) BuildGrades();
    }

    void BuildKinds()
    {
        int g = M.Gap, count = View.Shown.Count;
        var content = ContentOf(kinds);
        var l = kinds.List;
        int columns = Math.Max(1, (content.W + g) / (M.S(SwitchLeast) + g)), wide = (content.W - (columns - 1) * g) / columns, rows = (count + columns - 1) / columns, high = Rows(l, content, M.Tap, rows);
        for (int i = 0; i < count; i++)
        {
            var k = View.Shown[i];
            // the last one of an odd number takes its whole line
            bool whole = i == count - 1 && i % columns == 0;
            l.Parts.Add(Tick("kind " + Id((int)k), new PhoneRect(i % columns * (wide + g), i / columns * l.Row, whole ? content.W : wide, high), LootOptionView.LabelOf(k), View.On(k), () => View.Press(k)));
        }
        Barred(kinds);
        Kit.ButtonRow(kinds.Parts, "foot", FootOf(kinds), [new("cancel", T(LootOptionView.CancelLabel), CloseAsked), new("accept", T(LootOptionView.OkLabel), View.Ok, Look: PhoneLook.Yellow)], M.S(46));
    }

    void BuildGrades()
    {
        int g = M.Gap, size = M.S(42), head = M.S(84);
        var content = ContentOf(grades);
        grades.Parts.Add(Kit.Text("grade", T(LootOptionView.LabelOf(LootKind.Equip)), size, PhoneKit.Gold, content.X + g, content.Y + head / 2, width: content.W - 2 * g));
        var l = grades.List;
        int high = Rows(l, content with { Y = content.Y + head, H = content.H - head }, M.Tap, LootOptionView.Grades);
        for (int i = 0; i < LootOptionView.Grades; i++)
        {
            int row = i;
            l.Parts.Add(Tick("grade " + Id(i), new PhoneRect(0, i * l.Row, content.W, high), LootOptionView.GradeLabel(i), i == View.Grade, () => View.PickGrade(row), PhoneOptionWindow.DotOn, PhoneOptionWindow.DotOff, why: View.GradeCounts ? null : ""));
        }
        Barred(grades);
    }
}
