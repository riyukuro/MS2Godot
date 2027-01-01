using Ms2.Formats.World;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The story book laid out for fingers: the pages as large as the screen lets them, the way back left of them and the way on right, each
/// under a thumb. What it shows and sends is <see cref="CartoonView"/>'s, as for the window with a mouse.</summary>
public sealed class PhoneCartoonWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    readonly PhoneArea area;
    public PhoneArea Page => area;
    public CartoonView View { get; } = new();
    public override WindowView Shown => View;

    public PhoneCartoonWindow(PhoneKit kit) : base(kit)
    {
        area = AddArea("book", Inside.X, Inside.W, true);
        View.Moved = MarkAll;
        Take(View);
    }

    public override void Start() { ComesByItself(); SetTitle(default, null); MarkAll(); }

    protected override void Build(PhoneArea a)
    {
        var content = ContentOf(a);
        content = content with { H = FootOf(a).Y + M.Foot - content.Y };       // the turns stand beside the pages
        int g = M.Gap, side = Math.Max(M.S(230), M.Tap);
        bool single = View.Single;
        double wide = single ? View.Type == StoryBookTable.Sketchbook ? CartoonWindow.SheetWide : CartoonWindow.PageWide : 2 * CartoonWindow.PageWide;
        int between = single ? 0 : g, across = content.W - 2 * (side + g) - between;
        double k = Math.Min(across / wide, content.H / CartoonWindow.PageHigh);
        int high = (int)(CartoonWindow.PageHigh * k), each = (int)(wide * k) / (single ? 1 : 2);
        int x = content.X + (content.W - (single ? each : 2 * each + between)) / 2, y = content.Y + (content.H - high) / 2;
        Leaf("left", View.Left, new PhoneRect(x, y, each, high));
        if (!single) Leaf("right", View.Right, new PhoneRect(x + each + between, y, each, high));

        int tall = Math.Max(M.Big, M.S(260)), by = content.Y + (content.H - tall) / 2;
        Turn("prev", "$s_storybook_prev_page", true, View.PrevOn, content.X);
        Turn("next", "$s_storybook_next_page", false, View.NextOn, content.Right - side);

        void Turn(string name, string words, bool prev, bool on, int at)
        {
            var p = Kit.Button(name, new PhoneRect(at, by, side, tall), T(words), () => View.Turn(prev), on ? PhoneLook.Yellow : PhoneLook.Off, size: M.S(44), row: "turn");
            p.Again = true;     // who leafs taps fast
            a.Parts.Add(p);
        }

        void Leaf(string name, StoryBookTable.Page page, PhoneRect box)
        {
            var p = new PhonePart { Name = name, Kind = PhoneKind.Picture, Look = PhoneLook.Field, Box = box };
            if (page is { Image.Length: > 0 }) p.Icons.Add(new PhoneIcon(page.Image, box, PhoneKit.White) { WhenRead = true });
            a.Parts.Add(p);
            if (page is not { Text.Length: > 0 }) return;
            int n = 0, pitch = M.Text(52), size = M.Text(38);
            var lines = PhoneMarkup.Plain(page.Text, PhoneKit.White, PhoneLineKind.Main).SelectMany(l => Kit.Wrap(l.Runs, size, box.W - 2 * g)).Take(box.H / pitch).ToList();
            int free = box.H - lines.Count * pitch;
            int top = box.Y + (page.VAlign switch { "center" => free / 2, "bottom" => free, _ => 0 });
            foreach (var line in lines) a.Parts.Add(Kit.Line(name + " " + Id(n), line, size, box.X + g, top + n++ * pitch, pitch));
        }
    }
}
