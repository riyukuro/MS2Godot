using Ms2.Ui.Hud;

namespace Ms2Godot.Net;

/// <summary>What the own rock paper scissors state (StateMicroGameRps, statemicrogame.cpp) reads of the session: the event's
/// ticket and game data, the partner's object id and its played card.</summary>
public partial class LiveSession
{
    /// <summary>FUN_140b883c0 (@0x140b883c0): the rps event (CGameRule::GetRps) is held and the own count of its m_20 item, any
    /// rarity (Unk_Inventory::FUN_140a5f180(m_20, 0)), is above 0.</summary>
    public bool RpsTicket() => Rps.Current is { } e && Items.CountById(e.UnreadValue, 0) > 0;

    /// <summary>The held event's game data (GameEventRpsCli::OnStart loads it from the event's text), parsed once per text.</summary>
    public RpsGameData RpsGame()
    {
        var text = Rps.Current?.Title;
        if (text != rpsGameText) { rpsGameText = text; rpsGame = RpsGameData.Parse(text); }
        return rpsGame;
    }
    string rpsGameText;
    RpsGameData rpsGame;

    /// <summary>WorldService::FUN_141bd1530 then the PC's object id: the field PC (the own one too) with this character id;
    /// null when none is here.</summary>
    public int? FieldObjectOfCharacter(long characterId) =>
        OwnFieldCharacterId == characterId ? selfObject : remote?.ObjectOfCharacter(characterId);

    /// <summary>The own PC's feet in the client's z-up coordinates; null without the player.</summary>
    public System.Numerics.Vector3? OwnClientPosition => ClientPositionOf(player);

    /// <summary>StateMicroGameRps::GetPlayedCard (@0x140b871c0) of another field PC: its synced card, -1 when it is not in
    /// state 0x3c or not here.</summary>
    public int RpsCardOf(int objectId) => remote?.RpsCardOf(objectId) ?? -1;
}
