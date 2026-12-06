using Maple2.PacketLib.Tools;

namespace Ms2.Net.Packets;

/// <summary>
/// Inbound WaterGunSkill (RecvOp 0x12F, no GMS2 row): CSceneStateGame::OnWaterGunSkill (@0x14173f280, scenestategame.cpp:6884). u8 mode:
/// 0 i32 object id, then WaterGunBattleInfo::Read (@0x1408fdfe0, guess/watergunbattleinfo.cpp): bool flag, i32 value (the PC's water gun
/// battle record, PC::vfunc_116 answers the value while the flag is set and feature 0x10e is on); 1 and 2 i32 object id, i32 skill set
/// id (the own PC's AddSkillSet / RemoveSkillSet, then ApplySkillSet). Any other mode reads nothing.
/// </summary>
public abstract record WaterGunSkillMessage(byte Mode)
{
    public const byte InfoMode = 0, SkillSetOn = 1, SkillSetOff = 2;

    public static WaterGunSkillMessage Read(ByteReader r)
    {
        byte mode = r.ReadByte();
        return mode switch
        {
            InfoMode => new WaterGunInfo(r.ReadInt(), r.ReadBool(), r.ReadInt()),
            SkillSetOn or SkillSetOff => new WaterGunSkillSet(mode, r.ReadInt(), r.ReadInt()),
            _ => new WaterGunOther(mode),
        };
    }
}

/// <summary>Mode 0: the PC's WaterGunBattleInfo (flag m_bFlag, value m_nValue).</summary>
public sealed record WaterGunInfo(int ObjectId, bool Flag, int Value) : WaterGunSkillMessage(InfoMode);

/// <summary>Mode 1 (on) or 2 (off): a skill set of the own PC's skill system.</summary>
public sealed record WaterGunSkillSet(byte SetMode, int ObjectId, int SkillSetId) : WaterGunSkillMessage(SetMode)
{
    public bool On => Mode == SkillSetOn;
}

/// <summary>A mode the client does not handle.</summary>
public sealed record WaterGunOther(byte Other) : WaterGunSkillMessage(Other);
