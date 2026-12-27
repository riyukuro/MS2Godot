using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The rewards of a field boss for fingers: the boss left, its items right.</summary>
public sealed class PhoneBossRewardWindow : PhonePlainWindow<BossRewardModel>
{
    readonly PhoneArea boss, items;

    public PhoneBossRewardWindow(PhoneKit kit, BossRewardModel model = null) : base(kit, model)
    {
        int left = Math.Max(M.S(560), Inside.W / 4);
        boss = AddArea("boss", Inside.X, left);
        items = AddArea("items", Inside.X + left + M.Gap, Inside.W - left - M.Gap, true);
    }

    protected override void Refreshed(PlainDirty what)
    {
        if ((what & PlainDirty.Content) != 0) { SetTitle(PhoneMarkup.Text(Model.Title), null); Mark(boss); }
        if ((what & PlainDirty.Rows) != 0) Mark(items);
    }

    protected override void Build(PhoneArea area)
    {
        var c = ContentOf(area);
        if (area == boss)
        {
            // the picture's own shape, 98 x 99
            int wide = Math.Min(c.W, c.H * 2 / 3), high = wide * 99 / 98, lines = Math.Max(1, (c.Bottom - (c.Y + high + 2 * M.Gap)) / PhoneKit.LinePitch(M.Text(44)));
            if (Model.Portrait.Length > 0)
            {
                var p = new PhonePart { Name = "portrait", Kind = PhoneKind.Picture, Box = new PhoneRect(c.X + (c.W - wide) / 2, c.Y, wide, high) };
                p.Icons.Add(new PhoneIcon(Model.Portrait, p.Box));
                area.Parts.Add(p);
            }
            var (rows, size) = Kit.Fit(PhoneMarkup.Text(Model.Title), M.Text(44), c.W - 2 * M.Gap, c.Bottom - (c.Y + high + 2 * M.Gap), Math.Min(3, lines));
            int pitch = PhoneKit.LinePitch(size);
            for (int i = 0; i < rows.Length; i++)
                area.Parts.Add(Kit.Text("name " + i, rows[i], size, PhoneKit.Gold, c.X + c.W / 2, c.Y + high + 2 * M.Gap + pitch * i + pitch / 2, PhoneAlign.Middle, c.W - 2 * M.Gap));
        }
        else if (area == items)
        {
            int size = M.Text(40), top = c.Y + PhoneKit.LinePitch(size) + M.Gap;
            area.Parts.Add(Kit.Text("head", PhoneMarkup.Text(T("$s_boss_reward_name")), size, PhoneKit.White, c.X + M.Gap, c.Y + PhoneKit.LinePitch(size) / 2, width: c.W - 2 * M.Gap));
            Items(area, new PhoneRect(c.X, top, c.W, WholeOf(area).Bottom - top), Model.Slots, static i => "item " + i);
        }
    }
}
