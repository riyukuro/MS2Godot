using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The field rewards on a phone: the fields by level band at the left, the chosen one's rewards at the right.</summary>
public sealed class PhoneFieldRewardsWindow : PhonePlainWindow<FieldRewardsModel>
{
    const uint Soft = 0xccd2da;
    readonly PhoneArea fields, field;

    public PhoneFieldRewardsWindow(PhoneKit kit, FieldRewardsModel model = null) : base(kit, model)
    {
        int left = Math.Max(M.S(760), Inside.W / 3);
        fields = AddArea("fields", Inside.X, left, true);
        field = AddArea("field", Inside.X + left + M.Gap, Inside.W - left - M.Gap, true);
    }

    /// <summary>The rewards' amounts stand on the items like a stack's number.</summary>
    public override bool ShownOn(string binding, List<(string Name, object Value)> members)
    {
        if (!base.ShownOn(binding, members)) return false;
        members.RemoveAll(static m => m.Name == "itemCount");
        members.Add(("itemCount", Model.AmountOf(Model.Slots.IndexOf(binding))));
        return true;
    }

    protected override void Refreshed(PlainDirty what)
    {
        if ((what & PlainDirty.Content) != 0) SetTitle(T("$s_reward_dashboard_title"), null);
        if ((what & (PlainDirty.Rows | PlainDirty.Look)) != 0) Mark(fields);
        if ((what & (PlainDirty.Content | PlainDirty.Values)) != 0) Mark(field);
    }

    protected override void Build(PhoneArea area)
    {
        if (area == fields) BuildFields(area); else BuildField(area);
    }

    void BuildFields(PhoneArea area)
    {
        var l = area.List;
        int high = Rows(l, area.Box.Less(M.Gap), M.Button, Model.Rows.Count);
        for (int i = 0; i < Model.Rows.Count; i++)
        {
            var r = Model.Rows[i];
            int row = i, inset = r.Head ? 0 : 2 * M.Gap;
            bool on = !r.Head && r.MapId == Model.Selected;
            var p = new PhonePart
            {
                Name = r.Head ? "band " + i : "field " + r.MapId, Kind = PhoneKind.Field, Look = r.Head ? PhoneLook.CardHead : on ? PhoneLook.CardOn : PhoneLook.Card,
                Box = new PhoneRect(inset, i * l.Row, l.View.W - inset, high), Tap = r.Head ? null : () => Model.Pick(row), Chosen = on,
            };
            Kit.Put(p, FieldRewardsModel.LabelOf(r, T), M.S(42), PhoneKit.White, p.Box.X + 2 * M.Gap, p.Box.Y + high / 2, p.Box.W - 4 * M.Gap);
            l.Parts.Add(p);
        }
        Barred(area);
    }

    void BuildField(PhoneArea area)
    {
        var c = ContentOf(area);
        int size = M.S(42), pitch = PhoneKit.LinePitch(size), x = c.X + M.Gap, w = c.W - 2 * M.Gap, y = c.Y;
        if (!Model.Shown) { Hint(area, x, w); return; }
        int big = M.S(48), clock = (int)Math.Ceiling(Kit.Width(Model.TimeText(T), size)) + 2 * M.Gap;
        Line("name", Model.Name, big, PhoneKit.Gold, w);
        area.Parts.Add(Kit.Text("level", Model.LevelText(T), size, Soft, x, y + pitch / 2, width: w - clock));
        area.Parts.Add(Kit.Text("time", Model.TimeText(T), size, PhoneKit.Gold, x + w, y + pitch / 2, PhoneAlign.Right, clock));
        y += pitch;
        string next = Model.RefillText(T), about = Model.GuideText(T);
        int later = next.Length == 0 ? 0 : (int)Math.Ceiling(Kit.Width(next, size)) + 2 * M.Gap;
        if (later > 0) area.Parts.Add(Kit.Text("refill", next, size, PhoneKit.Gold, x + w, y + pitch / 2, PhoneAlign.Right, later));
        Line("drops", Model.DropsText(T), size, Soft, w - later);
        if (about.Length > 0)
        {
            y += M.Gap;
            int wide = Math.Min(w, Math.Max(M.S(280), (int)Math.Ceiling(Kit.Width(about, size)) + 4 * M.Gap));
            area.Parts.Add(Kit.Button("guide", new PhoneRect(x, y, wide, M.Button), about, ShowGuide));
            y += M.Button + M.Gap;
        }
        Line("possible", T("$s_reward_dashboard_possible"), size, PhoneKit.White, w);
        int end = WholeOf(area).Bottom;
        Items(area, new PhoneRect(x, y + M.Gap, w, end - y - M.Gap), Model.Slots, static i => "item " + i, left: true);

        void Line(string name, string s, int of, uint color, int room)
        {
            int high = PhoneKit.LinePitch(of);
            area.Parts.Add(Kit.Text(name, s, of, color, x, y + high / 2, width: room));
            y += high;
        }
    }

    /// <summary>What the movie's info mark says.</summary>
    void ShowGuide() => OpenPopup("guide", Inside, () =>
    {
        int size = M.S(42), w = Math.Min(M.S(1100), Inside.W - 2 * M.Gap), text = w - 4 * M.Gap, y = 0;
        var parts = new List<PhonePart>();
        int n = 0;
        foreach (var p in PhoneMarkup.Paragraphs(Model.GuideTip(T), PhoneKit.White)) y = Kit.Paragraph(parts, "about " + n++, p, size, 0, y, text);
        int h = Math.Min(y + 4 * M.Gap, Inside.H - 2 * M.Gap);
        var inside = PopupPanel(Inside.X + (Inside.W - w) / 2, Inside.Y + (Inside.H - h) / 2, w, h).Less(M.Gap);
        Popup.List.View = inside;
        Popup.List.Content = y;
        Popup.List.Parts.AddRange(parts);
    });

    /// <summary>Nothing is known of a field: the movie's hint says what the window is for.</summary>
    void Hint(PhoneArea area, int x, int w)
    {
        var (rows, size) = Kit.Fit(T("$s_reward_dashboard_hint"), M.S(42), w, area.Box.H / 2, 4);
        int pitch = PhoneKit.LinePitch(size), top = area.Box.Y + (area.Box.H - rows.Length * pitch) / 2;
        for (int i = 0; i < rows.Length; i++)
            area.Parts.Add(Kit.Text("hint " + i, rows[i], size, Soft, x + w / 2, top + i * pitch + pitch / 2, PhoneAlign.Middle, w));
    }
}
