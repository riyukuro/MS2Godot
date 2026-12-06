using Ms2.Avm2;
using Ms2.Net.Packets;

namespace Ms2.Ui.Hud;

/// <summary>
/// UIMicroGameRps (client/ms2/uimicrogamerps.cpp, UI id 0x4f60, type name "MicroGameRps", movie uimicrogamerps): the rock paper
/// scissors card pick with its countdown bar. A HUD part (UIHeadUpDisplay's, not a dialog); the ctor sets m_nCard = -1. PopUp
/// @0x140e66330 places the dialog and calls the movie's popUp, Hide @0x140e663b0 its hide. The movie's three buttons call
/// onSelectCard(card), the bar's end onSelectTimeUp (the pick goes out, a random one when none was made, GetRandomRange(3, 0)), and
/// a progress step onRandChat (the own player's random chat line while the round runs).
/// onRandChat ends in the own PC state's FUN_140b877c0 (the owner's <see cref="RandChat"/>).
/// STILL-OPEN: the dialog's place (UpdatePosition @0x140e664a0 reads two unrecovered constants relative to the player); the owner
/// places the dialog.
/// </summary>
public sealed class MicroGameRpsController : UiController
{
    public const int UiId = 0x4f60;
    public const string Name = "MicroGameRps";

    public override string Movie => "uimicrogamerps";
    public override string TypeName => Name;
    protected override string EntityMethod => "popUp";
    protected override bool IsDialog => false;
    public override int LoadLayer => CommonDepth.HeadUpDisplay;

    /// <summary>The micro game send (SendOp 0xA8).</summary>
    public Action<MicrogameSend> Send = _ => { };
    /// <summary>GetRandomRange(3, 0).</summary>
    public Func<int> RandomCard = () => Random.Shared.Next(3);
    /// <summary>OnRandChat: the own PC state's FUN_140b877c0 (a random play line to chat 0x17).</summary>
    public Action RandChat = () => { };

    /// <summary>m_nCard: the picked card, -1 for none.</summary>
    public int Card { get; private set; } = -1;
    public bool Shown { get; private set; }
    /// <summary>The card the last time-up sent.</summary>
    public int LastSent { get; private set; } = -1;

    /// <summary>PopUp @0x140e66330 (the round's start): no card yet, the movie's popUp.</summary>
    public void PopUp()
    {
        Card = -1;
        Shown = true;
        if (Host?.Entity != null) Host.Invoke(Host.Entity, "popUp");
    }

    /// <summary>Hide @0x140e663b0.</summary>
    public void Hide()
    {
        if (!Shown) return;
        Shown = false;
        if (Host?.Entity != null) Host.Invoke(Host.Entity, "hide");
    }

    /// <summary>OnLoadComplete: a pop up that came before the movie is applied.</summary>
    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        if (Shown && Host?.Entity != null) Host.Invoke(Host.Entity, "popUp");
    }

    /// <summary>vfunc_28 @0x140e66080: onSelectCard, onSelectTimeUp, onRandChat.</summary>
    public override bool OnCallback(string name, object[] args)
    {
        if (base.OnCallback(name, args)) return true;
        if (string.Equals(name, "onSelectCard", StringComparison.OrdinalIgnoreCase))
        {
            if (args is { Length: > 0 }) Card = Rt.ToInt32(args[0]);
            return true;
        }
        if (string.Equals(name, "onSelectTimeUp", StringComparison.OrdinalIgnoreCase))
        {
            SendPick();
            return true;
        }
        if (string.Equals(name, "onRandChat", StringComparison.OrdinalIgnoreCase))
        {
            RandChat();
            return true;
        }
        return false;
    }

    /// <summary>SendMicrogame: sub 7 and the card; a round without a pick sends a random one.</summary>
    void SendPick()
    {
        if (Card == -1) Card = RandomCard();
        LastSent = Card;
        Send(new RpsPlayCard(Card));
    }
}
