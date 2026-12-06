using Ms2.Net;
using Ms2.Net.Wire;

namespace Ms2.Ui.Hud;

/// <summary>
/// UIGemSettingDialog (client/ms2/uigemsettingdialog.cpp; UI id 0x4e75, UIModalDialog, type name "GemSettingDialog", movie
/// uigemsettingdialog): the transparency gem's setting, opened by the character window's gem config button
/// (<see cref="MyInfoController"/>, OnConfig: <see cref="Slot"/> is the gem's slot). OnLoadComplete (@0x141946140) closes without
/// the gem, else sets the ten boxes from its hidden flags; onOk (vfunc_28 @0x141946560) sends the boxes as BadgeEquip mode 3
/// (<see cref="GemSettingRequest"/>). The movie closes itself after onOk (OnCloseDialog); the gem changes only when the server's
/// badge packet comes back.
/// </summary>
public sealed class GemSettingDialogController : ModalDialogController
{
    public override string Movie => "uigemsettingdialog";
    protected override string EntityMethod => "onCancel";
    public override string TypeName => "GemSettingDialog";
    /// <summary>The ctor (@0x141946030) calls SetTweenEnabled(0).</summary>
    protected override bool TweenEnabled => false;

    public const int UiId = 0x4e75;
    public override int TypeId => UiId;

    /// <summary>The setting boxes in the packet's order (cap, eye, clothes, pants, mantle, ear, face hat, gloves, ring, shoes). The
    /// movie has no m_ri: GetCheckBoxValue of a missing child is 0 and SetCheckBoxValue does nothing.</summary>
    public static readonly string[] Boxes = { "m_cp", "m_ey", "m_cl", "m_pa", "m_mt", "m_ea", "m_fh", "m_gl", "m_ri", "m_sh" };

    /// <summary>DAT_1439f9284: the gem's slot, -1 for none.</summary>
    public int Slot = -1;
    /// <summary>GetTransparencyGem @0x1419469b0 (the local player's gem of type 1, PCGemEquip FUN_141270740(1)) as its ten hidden
    /// flags (PCGemEquip::IsSlotHidden); null without a local player or the gem.</summary>
    public Func<bool[]> TransparencyHidden = () => null;
    /// <summary>FUN_140710590: the send.</summary>
    public Action<IOutPacket> Send = _ => { };

    bool[] Gem() => Slot == -1 ? null : TransparencyHidden();

    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        var hidden = Gem();
        if (hidden == null) { Close(); return; }                            // vfunc_67
        for (int i = 0; i < Boxes.Length; i++) SetCheckBoxValue(Boxes[i], i < hidden.Length && hidden[i]);
    }

    /// <summary>vfunc_28 after UIDialog's: OnOk with a slot and the gem sends the setting; nothing else is taken.</summary>
    public override bool OnCallback(string name, object[] args)
    {
        if (!name.Equals("onOk", StringComparison.OrdinalIgnoreCase)) return false;
        if (Gem() == null) return true;
        var hidden = new bool[Boxes.Length];
        for (int i = 0; i < Boxes.Length; i++) hidden[i] = GetCheckBoxValue(Boxes[i]);
        Send(new GemSettingRequest((byte)Slot, hidden));
        return true;
    }

    /// <summary>GetCheckBoxValue @0x141946a70: the child box's IsSelected; 0 without the child.</summary>
    public bool GetCheckBoxValue(string box) => Host?.Child(box) is { } c && Host.Get(c, "selected") is true;

    /// <summary>SetCheckBoxValue @0x141946b10: the child box's SetSelected.</summary>
    void SetCheckBoxValue(string box, bool on)
    {
        if (Host?.Child(box) is { } c) Host.Set(c, "selected", on);
    }
}
