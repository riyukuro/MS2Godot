using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>The flag's gauge of the team battle as the engine draws it: whose half is how wide, and which way it goes.</summary>
public sealed class NativePvpFlagGauge : NativeShownPart
{
    /// <summary>The bar with its mark at the middle share: the original centres it by this width, whatever share it opens with.</summary>
    public static readonly RectD Room = new(0, -7, 237, 38);
    public const int First = 1, Last = 101;

    public NativePvpFlagGauge(UiHost host, object clip) : base(host, clip) { }
    public static NativePartHost NewHost(UiController c) => HostOf(c, Room);

    /// <summary>The red team's share, 1 for none and 101 for all of it.</summary>
    public int Percent { get; private set; } = First;
    /// <summary>One of the controller's three arrows.</summary>
    public int Arrow { get; private set; }

    public void Show(int percent, int arrow)
    {
        percent = Math.Clamp(percent, First, Last);
        if (percent == Percent && arrow == Arrow) return;
        (Percent, Arrow) = (percent, arrow);
        Mark();
    }
}
