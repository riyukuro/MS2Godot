using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The pets' page of a phone.</summary>
public sealed partial class PhonePetWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    public PetSystemView View { get; } = new();
    public override WindowView Shown => View;
    public PhonePetWindow(PhoneKit kit) : base(kit) { Take(View); }
    protected override void Build(PhoneArea area) { }
    public override void Start() { }
}
