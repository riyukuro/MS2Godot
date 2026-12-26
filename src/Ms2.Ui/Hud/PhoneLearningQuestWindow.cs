using Ms2.Ui.Items;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The learning quests laid out for fingers: the chapters and their quests left, the movie of the chosen one, its rewards and the button
/// that begins it right. What it shows and what a tap does is <see cref="LearningQuestView"/>'s, as for the window with a mouse.
/// </summary>
public sealed class PhoneLearningQuestWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double TreeWidth = 860;
    public const string TitlePicture = "component_v1#export_common_mainmanu@309";
    public static readonly string[] Pictures = [TitlePicture, MesoPicture];
    const string MesoPicture = "component_v1#export_icon_meso";

    readonly PhoneArea tree, page;
    public PhoneArea Tree => tree;
    public PhoneArea Page => page;
    public LearningQuestView View { get; } = new();
    public override WindowView Shown => View;

    public PhoneLearningQuestWindow(PhoneKit kit) : base(kit)
    {
        int left = M.S(TreeWidth);
        tree = AddArea("quests", Inside.X, left, true);
        page = AddArea("lesson", Inside.X + left + M.Gap, Inside.W - left - M.Gap, true);
        View.Moved = Changes;
        Take(View);
    }

    public override void Start() { SetTitle(T("$s_learningquest_title"), TitlePicture); MarkAll(); }

    void Changes(LearningChange what)
    {
        if ((what & LearningChange.Tree) != 0) Mark(tree);
        if ((what & (LearningChange.Page | LearningChange.Start)) == 0) return;
        if ((what & LearningChange.Page) != 0) { page.List.Scroll.Jump(0); if (PopupName != null) ClosePopup(); }
        Mark(page);
    }

    protected override void Build(PhoneArea area) { if (area == tree) BuildTree(); else if (area == page) BuildPage(); }

    bool placed;
    void BuildTree()
    {
        int g = M.Gap, inset = M.S(48);
        var view = tree.Box.Less(g);
        int high = Rows(tree.List, view, Math.Max(M.Tap, M.S(110)), View.Rows.Count);
        for (int i = 0; i < View.Rows.Count; i++)
        {
            int row = i;
            long id = View.IdOf(i);
            bool chapter = View.Rows[i].Quest < 0, on = i == View.Row;
            var p = Card("row " + Id(i), new PhoneRect(0, i * tree.List.Row, view.W, high), () => { if (row < View.Rows.Count && View.IdOf(row) == id) View.PickRow(row); }, on ? PhoneLook.CardOn : PhoneLook.Card);
            p.Dot = chapter && View.ChapterOf(i).IsNew;
            int x = chapter ? 2 * g : 2 * g + inset, room = view.W - x - 2 * g - (chapter ? M.S(60) : 0);
            Kit.Put(p, PhoneMarkup.Text(View.LabelOf(i)), M.S(42), chapter ? PhoneKit.Gold : PhoneKit.White, x, p.Box.Y + high / 2, room, cut: true);
            if (chapter) Kit.Put(p, View.ChapterOf(i).Open ? "\u2212" : "+", M.S(52), Soft, view.W - 2 * g, p.Box.Y + high / 2, M.S(50), align: PhoneAlign.Right);
            tree.List.Parts.Add(p);
        }
        Barred(tree);
        if (placed || View.Row < 0) return;
        placed = true;
        int shown = Math.Max(1, (tree.List.View.H + g) / tree.List.Row);
        tree.List.Scroll.Jump(Math.Clamp(View.Row - shown / 2, 0, Math.Max(0, View.Rows.Count - shown)) * tree.List.Row);
    }

    PhoneRect film;
    public override (PhoneArea Area, PhoneRect Box, string Movie)? Film => View.Video.Length == 0 ? null : (page, film, View.Video);

    void BuildPage()
    {
        var content = ContentOf(page);
        int g = M.Gap, head = M.S(84), slot = Math.Max(M.S(140), M.Tap), least = slot + M.S(72) + 2 * M.S(54);
        page.Parts.Add(Kit.Text("title", PhoneMarkup.Text(View.Title), M.S(46), PhoneKit.Gold, content.X + g, content.Y + M.S(30), width: content.W - 2 * g));
        // the movie is as wide as leaves the rewards their room
        int y = content.Y + head, room = content.Bottom - y - g - least, wide = Math.Min(content.W, room * 16 / 9), tall = wide * 9 / 16;
        film = new PhoneRect(content.X + (content.W - wide) / 2, y, wide, tall);
        page.Parts.Add(new PhonePart { Name = "movie", Kind = PhoneKind.Picture, Look = PhoneLook.Field, Box = film });
        y = film.Bottom + g;
        var l = page.List;
        l.Clear();
        l.View = new PhoneRect(content.X, y, content.W, content.Bottom - y);
        int half = (content.W - g) / 2;
        l.Content = Math.Max(Block("accept", 0, half, "$s_learningquest_reward_accept", View.Accept, "", ""), Block("complete", half + g, half, "$s_learningquest_reward_complete", View.Complete, View.Exp, View.Meso));
        l.Row = slot + g;
        Barred(page);
        page.Parts.Add(Kit.Button("start", FootOf(page), T("$s_learningquest_ok"), View.PickStart, PhoneLook.Yellow, View.CanStart ? null : View.IsOut ? T(WaitLabel) : ""));

        int Block(string name, int x, int width, string title, IReadOnlyList<ItemInfoSlot> items, string exp, string meso)
        {
            if (items.Count == 0 && exp.Length + meso.Length == 0) return 0;
            l.Parts.Add(Kit.Text("title " + name, T(title), M.S(38), Soft, x + g, M.S(28), width: width - 2 * g));
            int down = M.S(66), columns = Math.Max(1, (width - g) / (slot + g));
            for (int i = 0; i < items.Count; i++) l.Parts.Add(ItemAt(name + " " + Id(i), new PhoneRect(x + g + i % columns * (slot + g), down + i / columns * (slot + g), slot, slot), items[i], page, name));
            down += (items.Count + columns - 1) / columns * (slot + g);
            Line(exp, 0x8bdc26, "exp"); Line(meso, 0xffb400, "meso");
            return down;
            void Line(string text, uint color, string what)
            {
                if (text.Length == 0) return;
                int at = x + g, icon = M.S(38);
                if (what == "meso" && Kit.Font.Shape(MesoPicture) is > 0 and var shape)
                {
                    int wide = (int)Math.Round(icon * Math.Min(shape, 1)), tall = (int)Math.Round(wide / shape);
                    var p = new PhonePart { Name = "meso picture", Kind = PhoneKind.Picture, Box = new PhoneRect(at, down + M.S(24) - tall / 2, wide, tall) };
                    p.Icons.Add(new PhoneIcon(MesoPicture, p.Box));
                    l.Parts.Add(p);
                    at += wide + g;
                }
                l.Parts.Add(Kit.Text(what, PhoneMarkup.Text(text), M.S(38), color, at, down + M.S(24), width: x + width - g - at));
                down += M.S(54);
            }
        }
    }
}
