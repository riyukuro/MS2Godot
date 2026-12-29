using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The wardrobe laid out for fingers: the saved looks in a column with what is done to the open one, and beside them what it holds.
/// The kind of clothes stands over that, and can be chosen while the look is empty.</summary>
public sealed class PhoneClosetWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double TabsWide = 620;
    const int Columns = ClosetWindow.Columns;
    /// <summary>What an empty place is for.</summary>
    public static readonly string[] Pictures = Enumerable.Range(0, ClosetView.Count).Select(static g => PhoneBagWindow.KindPicture(ClosetView.KindOf(g))).Distinct().ToArray();

    readonly PhoneArea tabs, look;
    public PhoneArea Tabs => tabs;
    public PhoneArea Look => look;
    public ClosetView View { get; }
    public override WindowView Shown => View;
    /// <summary>Whether a keyboard is joined to the phone: without one a look has no use for a key.</summary>
    public Func<bool> HasKeys = static () => false;

    public PhoneClosetWindow(PhoneKit kit, ClosetView view) : base(kit)
    {
        View = view;
        int wide = Math.Min(Math.Max(M.S(TabsWide), 3 * M.Tap + 4 * M.Gap), Inside.W * 2 / 5);
        tabs = AddArea("looks", Inside.X, wide, true);
        look = AddArea("look", Inside.X + wide + M.Gap, Inside.W - wide - M.Gap);
        view.Moved = () => { Mark(tabs); Mark(look); };
        Take(view);
    }

    public override void Start()
    {
        SetTitle(T(ClosetView.TitleLabel), null);
        MarkAll();
    }

    protected override void Build(PhoneArea area)
    {
        if (area == tabs) BuildTabs(); else if (area == look) BuildLook();
    }

    Action Then(Action then) => () => { View.LeaveKey(); then(); };

    void BuildTabs()
    {
        int g = M.Gap, size = M.S(38), y = 0;
        // no buttons stand below the looks, and a list at rest cuts none of its rows
        var content = ContentOf(tabs);
        content = content with { H = Math.Max(1, (FootOf(tabs).Y + M.Foot - content.Y + g) / (M.Tap + g)) * (M.Tap + g) - g };
        var l = tabs.List;
        l.Clear();
        (l.Rim, l.View) = (M.Rim, content);
        for (int i = 0; i < View.Tabs.Count; i++, y += M.Tap + g)
        {
            int tab = i;
            var p = Card("look " + Id(i), new PhoneRect(0, y, content.W, M.Tap), Then(() => View.PickTab(tab)));
            p.Chosen = i == View.Current;
            Kit.Put(p, View.Tabs[i], M.S(44), p.Chosen ? PhoneKit.Gold : PhoneKit.White, 2 * g, y + M.Tap / 2, content.W - 4 * g, cut: true);
            l.Parts.Add(p);
        }
        if (View.CanAdd)
        {
            l.Parts.Add(Kit.Button("add", new PhoneRect(0, y, content.W, M.Tap), T(ClosetView.AddLabel), Then(View.Add), size: size));
            y += M.Tap + g;
        }
        if (View.Current >= 0)
        {
            l.Parts.Add(Kit.Button("rename", new PhoneRect(0, y, content.W, M.Tap), T(ClosetView.RenameLabel), Then(() => View.Rename(View.Current)), size: size));
            y += M.Tap + g;
            if (HasKeys())
            {
                string word = T(ClosetView.KeyLabel);
                var key = Kit.Button("key", new PhoneRect(0, y, content.W, M.Tap), View.Asking ? "..." : View.KeyName.Length > 0 ? word + ": " + View.KeyName : word,
                    () => { if (View.Asking) View.LeaveKey(); else View.AskKey(); }, size: size);
                key.Chosen = View.Asking;
                l.Parts.Add(key);
                y += M.Tap + g;
            }
        }
        (l.Content, l.Row) = (y - g, M.Tap + g);
        Barred(tabs);
    }

    void BuildLook()
    {
        int g = M.Gap;
        var content = ContentOf(look);
        var kinds = new List<PhoneKit.Cell>();
        for (int i = 0; i < View.Layers; i++)
        {
            int layer = i;
            kinds.Add(new("kind " + Id(i), T(ClosetView.LayerLabel(i)), Then(() => View.PickLayer(layer)), View.CanLayer || i == View.Layer ? null : ""));
        }
        Kit.TabRow(look.Parts, "kinds", content with { H = M.Tap }, kinds, View.Layer, M.S(40));

        int rows = (ClosetView.Count + Columns - 1) / Columns, top = content.Y + M.Tap + g, room = content.Y + content.H - top;
        int cell = Math.Min((content.W - (Columns + 1) * g) / Columns, (room - (rows - 1) * g) / rows);
        int left = content.X + (content.W - Columns * cell - (Columns - 1) * g) / 2;
        top += (room - rows * cell - (rows - 1) * g) / 2;
        for (int i = 0; i < ClosetView.Count; i++)
        {
            int group = i;
            var box = new PhoneRect(left + i % Columns * (cell + g), top + i / Columns * (cell + g), cell, cell);
            string name = "slot " + Id(i);
            if (View[i] is { } item)
            {
                var p = Kit.SlotAt(name, 0, box, () => { View.LeaveKey(); ShowItem(item, look, View.SlotTip(group)); }, "slots " + Id(i / Columns));
                p.Shows = item;
                look.Parts.Add(p);
            }
            else
            {
                var p = Kit.SlotAt(name, 0, box, null, "slots " + Id(i / Columns));
                p.Look = PhoneLook.None;
                p.Icons.Add(new PhoneIcon(PhoneBagWindow.KindPicture(ClosetView.KindOf(i)), box));
                look.Parts.Add(p);
            }
        }

        int size = M.S(44);
        Kit.ButtonRow(look.Parts, "foot", FootOf(look),
        [
            new("clear", T(ClosetView.ClearLabel), Then(View.Clear), View.CanClear ? null : ""), new("save", T(ClosetView.SaveLabel), Then(View.Save)),
            new("puton", T(ClosetView.PutOnLabel), Then(View.PutOn), Look: PhoneLook.Yellow),
        ], size);
    }
}
