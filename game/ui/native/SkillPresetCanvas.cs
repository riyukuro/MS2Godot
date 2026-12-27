using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The ready ways to spend the skill points drawn natively: the picture of <see cref="SkillPresetWindow"/>.</summary>
public sealed partial class SkillPresetCanvas : PlacedCanvas
{
    public const string Movie = "uiskillbookautodistributedialog";
    const string Dialog = "skillbook_dialog_auto_distribute", Preset = "skillbook_dialog_auto_distribute_button";
    static readonly StringName NodeName = "SkillPresetCanvas";

    readonly SkillPresetWindow win;
    readonly SkillPresetView view;

    public SkillPresetCanvas(SkillPresetWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        (win, view) = (host.Window, host.Window.View);
        Name = NodeName;
    }

    static NativePicture Panel(NativePictures p, int presets) => p.Fitted(Dialog, "m_bg", 0, At(SkillPresetWindow.Wide, SkillPresetWindow.Edges + presets * SkillPresetWindow.Step));

    protected override bool HasLight => false;

    public static void Ask(NativePictures p)
    {
        AskPlain(p, null, 0);
        for (int i = 1; i <= SkillBookAutoDistributeController.Buttons; i++) Panel(p, i);
        Frame(p, Dialog);
        Rests(p, Preset);
    }

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, Panel(pics, view.Presets.Count), Vector2.Zero);
        foreach (var t in Frame(pics, Dialog).Texts) DrawText(back, t, assets.Str(SkillPresetView.TitleLabel), Vector2.Zero);
    }

    protected override Face? FaceOf(in Place p) => (SkillPresetSpot)p.Part switch
    {
        SkillPresetSpot.Close => new(Exit),
        SkillPresetSpot.Preset => new(Preset, view.Presets[p.Index].Name),
        _ => null,
    };
}
