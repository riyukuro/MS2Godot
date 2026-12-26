using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Quest;

namespace Ms2.Ui.Hud;

/// <summary>
/// The global client's question whether a pack's gift is taken on this server, and its answer: CNetworkService::gms2_OnMsgBox and the
/// box's callbacks gms2_OnMeretGiftAnswer / gms2_OnItemGiftAnswer (networkservice.cpp:1358-1402). Button 0 (yes) takes it; every other
/// way out of the box says no.
/// </summary>
public static class GiftBox
{
    /// <summary>Shows the question; <paramref name="itemName"/> gives an item's name, <paramref name="send"/> takes the answer.
    /// The box, or null for a mode the client does not know.</summary>
    public static MessageBoxData Show(GiftAsk ask, Func<int, string> itemName, Action<IOutPacket> send)
    {
        MessageBoxData box;
        switch (ask)
        {
            case GiftAsk.Merets m:
                box = Ask(Text("s_founderspack_ask_recv_merat", m.Pack), taken => send(new MeretGiftAnswer(m.Id, taken)));
                box.Append((uint)m.Id);
                break;
            case GiftAsk.Item i:
                box = Ask(Text("s_provider_pack_ask_recv_unique", i.Pack, itemName(i.ItemId)), taken => send(new ItemGiftAnswer(i.Id, i.Second, taken)));
                box.Append((uint)i.Id);
                box.Append(i.Second);
                break;
            default: return null;
        }
        MessageBoxQueue.Show(box);
        return box;
    }

    static MessageBoxData Ask(string text, Action<bool> answer)
    {
        var box = MessageBoxQueue.CreateWithCallback(text, 1, (button, _) => { answer(button == 0); return true; });
        box.EnterAllowed = false;       // FUN_141a024a0(0)
        return box;
    }

    static string Text(string key, params object[] args) => ClientFormat.Format(MessageBoxData.CommonByKey(key) ?? "", args);
}
