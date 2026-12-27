using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

/// <summary>The small npc talk used with the pad. It stands beside the game, so the pad stays with the field until the player goes to it.</summary>
public sealed partial class PopupTalkHost
{
    static PopupTalkSpot SpotOf(in PadPart p) => (PopupTalkSpot)p.Kind;

    protected override bool HasPadPlaces => true;
    protected override bool PadEntersByItself => false;
    protected override object PadPage => Window.Line;
    protected override (int Kind, int Index) PadFirst => ((int)PopupTalkSpot.Next, 0);
    protected override void PadPlaces(PadParts into)
    {
        into.Begin();
        if (Window.Line.End != null) Add(PopupTalkSpot.End);
        Add(PopupTalkSpot.Next);

        void Add(PopupTalkSpot button)
        {
            var b = Window.Box(button);
            into.Add(button, 0, b.X, b.Y, b.W, b.H);
        }
    }
    protected override void PadLight(in PadPart p) => Window.MouseMove(p.MiddleX, p.MiddleY);
    protected override string PadWord(in PadPart p) => Window.LabelOf(SpotOf(p));
    protected override void PadPress(in PadPart p, PadMenu menu) => Window.Press(SpotOf(p));
    protected override string PadItemSlot(in PadPart p) => null;
}
