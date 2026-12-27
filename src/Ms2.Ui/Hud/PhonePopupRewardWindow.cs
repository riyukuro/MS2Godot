using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The weekly reward's details on a phone: the counts and the reset on the left, the steps with their items on the right.</summary>
public sealed class PhonePopupRewardWindow : PhoneRewardPage<PopupRewardModel>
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
        var c = ContentOf(area);
        if (area == counts)
        {
            Counts(area.Parts, c, Model);
            if (Model.ResetVisible) Reset(area.Parts, FootOf(area), Model);
        }
        else if (area == steps)
        {
            c = WholeOf(area);
            var g = GridOf(Model, c.W);
            Begin(area, c, g.Pitch, g.High);
            Steps(area, g, Math.Max(0, (c.H - g.High) / 2), Model);
            End(area);
        }
    }
}
