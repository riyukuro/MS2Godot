using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>A field's screen mask without its movie (ours): one picture over the whole stage (<see cref="ScreenMaskController"/>).</summary>
public sealed class NativeScreenMask : NativeShownPart
{
    /// <summary>The picture's size: the movie has it one unit larger than the stage.</summary>
    public double Width { get; private set; }
    public double Height { get; private set; }

    public static NativePartHost NewHost(ScreenMaskController c) => new(c, 1920, 1080);

    public NativeScreenMask(UiHost host) : base(host, host.Entity) { }

    public void SetSize(double stageW, double stageH)
    {
        if (Width == stageW + 1 && Height == stageH + 1) return;
        (Width, Height) = (stageW + 1, stageH + 1);
        Mark();
    }
}
