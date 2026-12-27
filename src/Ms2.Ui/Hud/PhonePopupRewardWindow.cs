using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The weekly reward's details on a phone: the counts and the reset on the left, the steps with their items on the right.</summary>
public sealed class PhonePopupRewardWindow : PhonePlainWindow<PopupRewardModel>
{
    readonly PhoneArea counts, steps;

    public PhonePopupRewardWindow(PhoneKit kit, PopupRewardModel model = null) : base(kit, model)
    {
        int left = Math.Max(M.S(560), Inside.W / 4);
        counts = AddArea("counts", Inside.X, left);
        steps = AddArea("steps", Inside.X + left + M.Gap, Inside.W - left - M.Gap, true);
    }

    protected override void Refreshed(PlainDirty what)
    {
        if ((what & PlainDirty.Content) != 0) SetTitle(PhoneMarkup.Text(T("$s_dungeon_popup_reward_title")), null);
        if ((what & (PlainDirty.Content | PlainDirty.Values)) != 0) Mark(counts);
        if ((what & PlainDirty.Rows) != 0) Mark(steps);
    }

    protected override void Build(PhoneArea area)
    {
        if (area == counts) Counts(area, ContentOf(area));
        else if (area == steps) Steps(area, ContentOf(area));
    }

    void Counts(PhoneArea area, PhoneRect c)
    {
        int foot = Model.ResetVisible ? M.Foot + M.Gap : 0, middle = c.X + c.W / 2;
        var (head, size) = Kit.Fit(PhoneMarkup.Text(T("$s_dungeon_popup_reward_count")), M.Text(40), c.W, c.H, 3);
        int pitch = PhoneKit.LinePitch(size), y = c.Y + pitch / 2;
        for (int i = 0; i < head.Length; i++, y += pitch)
            area.Parts.Add(Kit.Text("head " + i, head[i], size, PhoneKit.White, middle, y, PhoneAlign.Middle, c.W));
        int big = M.Text(88), line = PhoneKit.LinePitch(big);
        y += (line - pitch) / 2 + M.Gap;
        area.Parts.Add(Kit.Text("weekly", PhoneMarkup.Text(Model.Weekly), big, PhoneKit.Gold, middle, y, PhoneAlign.Middle, c.W));
        if (Model.DailyVisible)
            area.Parts.Add(Kit.Text("daily", PhoneMarkup.Text(Model.Daily), M.Text(40), PhoneKit.White, middle,
                y + line / 2 + M.Gap + PhoneKit.LinePitch(M.Text(40)) / 2, PhoneAlign.Middle, c.W));
        if (foot > 0)
            area.Parts.Add(Kit.Button("reset", new PhoneRect(c.X, c.Bottom - M.Foot, c.W, M.Foot), PhoneMarkup.Text(T("$s_dungeon_popup_reward_reset")), Model.AskReset,
                why: Model.ResetEnabled ? null : "", size: M.Text(40)));
    }

    void Steps(PhoneArea area, PhoneRect c)
    {
        int n = Model.Steps.Count, size = M.Text(38), line = PhoneKit.LinePitch(size), cell = Math.Max(M.S(156), M.Tap), bar = M.S(20);
        int wide = cell + M.Gap;
        foreach (var s in Model.Steps) wide = Math.Max(wide, (int)Math.Ceiling(Kit.Width(PhoneMarkup.Text(s.Count), size)) + 2 * M.Gap);
        int columns = Math.Clamp(c.W / wide, 1, Math.Max(1, n)), rows = (n + columns - 1) / Math.Max(1, columns);
        int high = cell + M.Gap + bar + M.Gap + line, pitch = high + 2 * M.Gap, step = c.W / columns;
        area.List.Clear();
        area.List.View = c;
        area.List.Rim = M.Rim;
        area.List.Row = pitch;
        area.List.Content = Math.Max(0, rows * pitch - 2 * M.Gap);
        int top = Math.Max(0, (c.H - area.List.Content) / 2);
        for (int i = 0; i < n; i++)
        {
            var (s, index) = (Model.Steps[i], i);
            int x = i % columns * step, y = top + i / columns * pitch;
            var box = new PhoneRect(x + (step - cell) / 2, y, cell, cell);
            var slot = Kit.SlotAt("item " + i, i, box, () => Details(index));
            slot.Binding = s.Binding;
            if (s.Binding != null) slot.Hold = () => Details(index);
            area.List.Parts.Add(slot);
            area.List.Parts.Add(new PhonePart { Name = "gauge " + i, Kind = PhoneKind.Line, Look = s.Reached ? PhoneLook.CardOn : PhoneLook.Field,
                Box = new PhoneRect(x + M.Gap / 2, y + cell + M.Gap, step - M.Gap, bar) });
            area.List.Parts.Add(Kit.Text("count " + i, PhoneMarkup.Text(s.Count), size, s.Reached ? PhoneKit.Gold : PhoneKit.White,
                x + step / 2, y + cell + M.Gap + bar + M.Gap + line / 2, PhoneAlign.Middle, step - M.Gap));
        }
        area.List.Sized();
        area.List.Bar = area.List.Content > c.H ? new PhoneRect(area.Box.Right - M.S(11), c.Y, M.S(6), c.H) : default;
    }

    void Details(int i)
    {
        if (i < Model.Steps.Count && Model.Steps[i].Binding is { } binding) ShowDetails(binding, steps.Box);
    }
}
