using Ms2.Net.Packets;

namespace Ms2Godot.Net;

/// <summary>
/// What a body model is built from for one character on the field: the user block's gender, job and skin colour and the worn items
/// the layer shows (<see cref="WornEquips.Look"/>). The own character's come from MyCharacter, another player's from the layer's
/// record of its FieldAddUser and the item updates since.
/// </summary>
public sealed record CharacterLook(long CharacterId, string Name, byte Gender, int Job, IReadOnlyList<EquipItem> Items, SkinColor Skin);
