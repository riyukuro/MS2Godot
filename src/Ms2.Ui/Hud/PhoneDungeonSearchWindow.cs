using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The dungeon search on a phone: the two searches on the left; on the right, in one list, the other contents and the weekly rewards.</summary>
public sealed class PhoneDungeonSearchWindow : PhoneRewardPage<DungeonSearchModel>
{
    const int SubColumns = 3;
    readonly PhoneArea match, more;

    public PhoneDungeonSearchWindow(PhoneKit kit, DungeonSearchModel model = null) : base(kit, model)
    {
        int left = (Inside.W - M.Gap) / 2;
        match = AddArea("match", Inside.X, left);
        more = AddArea("more", Inside.X + left + M.Gap, Inside.W - left - M.Gap, true);
    }

    protected override void Refreshed(PlainDirty what)
    {
        if ((what & PlainDirty.Content) != 0) { SetTitle(PhoneMarkup.Text(T("$s_dungeonSearch_title")), null); Mark(match); }
        if ((what & (PlainDirty.Rows | PlainDirty.Values)) != 0) Mark(more);
    }

    protected override void Build(PhoneArea area)
    {
        if (area == match) Pages(area, ContentOf(area));
        else if (area == more) More(area, ContentOf(area));
    }

    void Pages(PhoneArea area, PhoneRect c)
    {
        int high = (c.H - M.Gap) / DungeonSearchModel.Pages;
        for (int n = 0; n < DungeonSearchModel.Pages; n++)
        {
            var (p, page) = (Model.PageOf(n), n);
            var card = new PhoneRect(c.X, c.Y + n * (high + M.Gap), c.W, high);
            area.Parts.Add(new PhonePart { Name = "page " + n, Kind = PhoneKind.Field, Look = PhoneLook.Card, Box = card });
            var row = new PhoneRect(card.X + M.Gap, card.Bottom - M.Gap - M.Foot, card.W - 2 * M.Gap, M.Foot);
            int room = row.Y - M.Gap - card.Y - M.Gap, middle = card.X + card.W / 2;
            string wait = p.Searching ? PhoneMarkup.Text(T("$s_dungeonSearch_progress_message")) : null;
            var (head, size) = Kit.Fit(PhoneMarkup.Text(p.Title ?? ""), M.Text(56), row.W, wait == null ? room : room * 2 / 3, 2);
            int pitch = PhoneKit.LinePitch(size), small = PhoneKit.LinePitch(M.Text(40));
            int y = card.Y + M.Gap + (room - head.Length * pitch - (wait == null ? 0 : small + M.Gap)) / 2 + pitch / 2;
            for (int i = 0; i < head.Length; i++, y += pitch)
                area.Parts.Add(Kit.Text($"title {n} {i}", head[i], size, PhoneKit.White, middle, y, PhoneAlign.Middle, row.W));
            if (wait != null) area.Parts.Add(Kit.Text("wait " + n, wait, M.Text(40), PhoneKit.Gold, middle, y - pitch / 2 + M.Gap + small / 2, PhoneAlign.Middle, row.W));
            string why = p.Enabled && !p.Waits ? null : "";
            int half = (row.W - M.Gap) / 2;
            area.Parts.Add(Kit.Button("setting " + n, new PhoneRect(row.X, row.Y, half, row.H), PhoneMarkup.Text(T(DungeonSearchWindow.SettingTip(n))), () => Model.Setting(page),
                why: p.Enabled ? null : ""));
            var go = new PhoneRect(row.Right - half, row.Y, half, row.H);
            area.Parts.Add(p.Searching
                ? Kit.Button("cancel " + n, go, PhoneMarkup.Text(T("$s_dungeonSearch_cancel_button")), () => Model.Cancel(), why: why)
                : Kit.Button("find " + n, go, PhoneMarkup.Text(T("$s_dungeonSearch_find_button")), () => Model.Find(page), PhoneLook.Yellow, why));
        }
    }

    void More(PhoneArea area, PhoneRect c)
    {
        Begin(area, c, 0, 0);
        int gap = M.Gap, at = 0, y = 0, count = 0;
        for (int i = 0; i < DungeonSearchModel.Subs; i++) if (Model.HasSub(i)) count++;
        for (int i = 0; i < DungeonSearchModel.Subs; i++)
        {
            if (!Model.HasSub(i)) continue;
            // a row's buttons share its whole width to the pixel, the last row's too
            int sub = i, column = at % SubColumns, n = Math.Min(SubColumns, count - at + column), x = column * (c.W + gap) / n, end = (column + 1) * (c.W + gap) / n - gap;
            area.List.Parts.Add(Kit.Button("sub " + i, new PhoneRect(x, y + at / SubColumns * (M.Button + gap), end - x, M.Button),
                PhoneMarkup.Text(T(DungeonSearchWindow.SubKey(i))), () => Model.Sub(sub), PhoneLook.Cell));
            at++;
        }
        y = (at + SubColumns - 1) / SubColumns * (M.Button + gap) - gap;
        if (Model.RewardShown)
        {
            var m = Model.Reward;
            y = Counts(area.List.Parts, new PhoneRect(0, y + 2 * gap, c.W, c.H), m) + gap;
            if (m.ResetVisible)
            {
                Reset(area.List.Parts, new PhoneRect((c.W - c.W / 2) / 2, y, c.W / 2, M.Button), m);
                y += M.Button + gap;
            }
            var g = GridOf(m, c.W);
            Steps(area, g, y + gap, m);
            y += gap + g.High;
        }
        area.List.Content = y;
        End(area);
    }
}
