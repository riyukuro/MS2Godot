using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>The quiz event's two prizes as the engine draws them. The mouse drags the panel by all of its ground, as the movie's (its m_dragBar lies over the whole).</summary>
public sealed class NativePrizeMoney : NativeDraggedPart
{
    public const double Wide = 362, High = 126;
    public static readonly RectD Room = new(0, 0, Wide, High);

    public NativePrizeMoney(UiHost host, AsSprite clip) : base(host, clip) { }
    public static NativePartHost NewHost(UiController c) => HostOf(c, Room);

    protected override RectD Grip => Room;

    public string Total { get; private set; } = "";
    public string PerWinner { get; private set; } = "";

    public void Show(string total, string perWinner)
    {
        if (total == Total && perWinner == PerWinner) return;
        (Total, PerWinner) = (total, perWinner);
        Mark();
    }
}
