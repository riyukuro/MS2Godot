using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

public enum SkillPresetSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Preset }

/// <summary>The ready ways to spend the skill points for a mouse, in the places of the original's: one button for each.</summary>
public sealed class SkillPresetWindow : PlacedWindow
{
    public const double Wide = 282, Edges = 65, Step = 42, PresetX = 10, PresetY = 56, PresetWide = 262, PresetHigh = 42;

    static readonly PressSounds sounds = PressSounds.Of((SkillPresetSpot.None, "nothing"), (SkillPresetSpot.Body, "the panel"), (SkillPresetSpot.Bar, "the title bar"));

    public SkillPresetView View { get; }
    /// <summary>It is as high as its buttons need now.</summary>
    public Action Sized = static () => { };

    public SkillPresetWindow(SkillPresetView view)
    {
        View = view;
        view.CentredSize = (Wide, HeightOf(SkillBookAutoDistributeController.Buttons));
        view.Moved = () => { Relay(PlacedMarks.All & ~PlacedMarks.Own); Sized(); };
        view.Back = Back;
    }

    public override double Width => Wide;
    public override double Height => HeightOf(View.Presets.Count);
    /// <summary>The height with so many buttons.</summary>
    public static double HeightOf(int presets) => Edges + presets * Step;
    public override double BarHeight => 48;
    public override PressSounds Sounds => sounds;

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        for (int i = 0; i < View.Presets.Count; i++) into.Add((int)SkillPresetSpot.Preset, i, PresetX, PresetY + i * Step, PresetWide, PresetHigh, i + 1, false, FingerHit.Target, true);
        into.Add((int)SkillPresetSpot.Close, 0, 246, 12, 26, 27, 0, false, FingerHit.Target, true);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        if ((SkillPresetSpot)hit.Part == SkillPresetSpot.Preset) View.Choose(hit.Index);
    }

    public override (int Part, int Index) PadFirst => View.Presets.Count > 0 ? ((int)SkillPresetSpot.Preset, 0) : ((int)SkillPresetSpot.Close, 0);
}
