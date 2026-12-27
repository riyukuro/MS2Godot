using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

/// <summary>The control presets' places for the pad's focus: the two buttons.</summary>
public sealed partial class KeySettingSelectWindow
{
    internal void PadPlaces(PadParts into)
    {
        into.Begin();
        if (!Model.Enabled) return;
        for (int i = 0; i < Presets; i++) into.Add(KeySettingSelectPart.Button, i, buttons[i].X, buttons[i].Y, buttons[i].W, buttons[i].H);
    }

    internal void Light(KeySettingSelectHit on) => Look(on, default);
    internal void PadClick(KeySettingSelectHit on) => Click(on);
}

public sealed partial class KeySettingSelectWindowHost
{
    static KeySettingSelectHit HitOf(in PadPart p) => new((KeySettingSelectPart)p.Kind, p.Index);

    protected override bool HasPadPlaces => true;
    protected override void PadPlaces(PadParts into) => Window.PadPlaces(into);
    protected override (int Kind, int Index) PadFirst => ((int)KeySettingSelectPart.Button, 0);
    protected override long PadThing(in PadPart p) => 0;
    protected override void PadLight(in PadPart p) => Window.Light(HitOf(p));
    protected override string PadWord(in PadPart p) => (KeySettingSelectPart)p.Kind == KeySettingSelectPart.Button ? PadOwn("choose") : null;
    protected override void PadPress(in PadPart p, PadMenu menu) => Window.PadClick(HitOf(p));
    protected override string PadItemSlot(in PadPart p) => null;
}
