using Ms2.Net.Packets;
using Ms2.Ui.Hud;

namespace Ms2Godot.Net;

/// <summary>Packets only the global client reads.</summary>
public partial class LiveSession
{
    /// <summary>MsgBox (GMS2 0x124): the gift question. The KMS client has no case for the packet.</summary>
    void OnGiftAsk(GiftAsk ask) => GiftBox.Show(ask, id => CashTables().ItemName(id) ?? "", Send);
}
