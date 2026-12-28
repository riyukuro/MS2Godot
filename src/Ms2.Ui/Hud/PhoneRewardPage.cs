using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>A phone's page with the weekly dungeon rewards on it: the counts, the button that starts the week again and the steps with
/// their items. The page says where each of them is.</summary>
public abstract class PhoneRewardPage<TModel>(PhoneKit kit, TModel model) : PhonePlainWindow<TModel>(kit, model) where TModel : PlainModel, new()
{
    /// <summary>The counts from the top of a place down; the end of the last line.</summary>
    protected int Counts(List<PhonePart> into, PhoneRect c, PopupRewardModel m)
    {
        int middle = c.X + c.W / 2;
        var (head, size) = Kit.Fit(PhoneMarkup.Text(T("$s_dungeon_popup_reward_count")), M.Text(40), c.W, c.H, 3);
        int pitch = PhoneKit.LinePitch(size), y = c.Y + pitch / 2;
        for (int i = 0; i < head.Length; i++, y += pitch)
            into.Add(Kit.Text("head " + i, head[i], size, PhoneKit.White, middle, y, PhoneAlign.Middle, c.W));
        int big = M.Text(88), line = PhoneKit.LinePitch(big), small = PhoneKit.LinePitch(M.Text(40));
        y += (line - pitch) / 2 + M.Gap;
        into.Add(Kit.Text("weekly", PhoneMarkup.Text(m.Weekly), big, PhoneKit.Gold, middle, y, PhoneAlign.Middle, c.W));
        if (!m.DailyVisible) return y + line / 2;
        into.Add(Kit.Text("daily", PhoneMarkup.Text(m.Daily), M.Text(40), PhoneKit.White, middle, y + line / 2 + M.Gap + small / 2, PhoneAlign.Middle, c.W));
        return y + line / 2 + M.Gap + small;
    }

    protected void Reset(List<PhonePart> into, PhoneRect box, PopupRewardModel m) =>
        into.Add(Kit.Button("reset", box, PhoneMarkup.Text(T("$s_dungeon_popup_reward_reset")), m.AskReset, why: m.ResetEnabled ? null : "", size: M.Text(40)));

    /// <summary>How the steps are laid out in a width.</summary>
    protected readonly record struct StepGrid(int Left, int Columns, int Wide, int Pitch, int High, int Cell, int Size);

    protected StepGrid GridOf(PopupRewardModel m, int width)
    {
        int n = m.Steps.Count, size = M.Text(38), cell = Math.Max(M.S(156), M.Tap), wide = cell + M.Gap;
        foreach (var s in m.Steps) wide = Math.Max(wide, (int)Math.Ceiling(Kit.Width(PhoneMarkup.Text(s.Count), size)) + 2 * M.Gap);
        int columns = Math.Clamp(width / wide, 1, Math.Max(1, n)), rows = (n + columns - 1) / columns;
        int pitch = cell + M.Gap + M.S(20) + M.Gap + PhoneKit.LinePitch(size) + 2 * M.Gap;
        wide = width / columns;
        // the pixels the columns leave over go to both sides
        int left = (width - (columns - 1) * wide - cell) / 2 - (wide - cell) / 2;
        return new(left, columns, wide, pitch, Math.Max(0, rows * pitch - 2 * M.Gap), cell, size);
    }

    /// <summary>The steps in an area's list, from a height of its content on. A tap or a held finger shows an item's details.</summary>
    protected void Steps(PhoneArea area, in StepGrid g, int top, PopupRewardModel m)
    {
        int bar = M.S(20);
        for (int i = 0; i < m.Steps.Count; i++)
        {
            var (s, index) = (m.Steps[i], i);
            int x = g.Left + i % g.Columns * g.Wide, y = top + i / g.Columns * g.Pitch, under = y + g.Cell + M.Gap;
            void Details() { if (index < m.Steps.Count && m.Steps[index].Binding is { } binding) ShowDetails(binding, area.Box); }
            var slot = Kit.SlotAt("item " + i, i, new PhoneRect(x + (g.Wide - g.Cell) / 2, y, g.Cell, g.Cell), Details);
            slot.Binding = s.Binding;
            if (s.Binding != null) slot.Hold = Details;
            area.List.Parts.Add(slot);
            area.List.Parts.Add(new PhonePart { Name = "gauge " + i, Kind = PhoneKind.Line, Look = s.Reached ? PhoneLook.CardOn : PhoneLook.Field,
                Box = new PhoneRect(x + M.Gap / 2, under, g.Wide - M.Gap, bar) });
            area.List.Parts.Add(Kit.Text("count " + i, PhoneMarkup.Text(s.Count), g.Size, s.Reached ? PhoneKit.Gold : PhoneKit.White,
                x + g.Wide / 2, under + bar + M.Gap + PhoneKit.LinePitch(g.Size) / 2, PhoneAlign.Middle, g.Wide - M.Gap));
        }
    }

    /// <summary>Empties an area's list and gives it its view and its rows.</summary>
    protected void Begin(PhoneArea area, PhoneRect view, int row, int content)
    {
        area.List.Clear();
        (area.List.View, area.List.Rim, area.List.Row, area.List.Content) = (view, M.Rim, row, content);
    }

    protected void End(PhoneArea area)
    {
        area.List.Sized();
        Barred(area);
    }
}
