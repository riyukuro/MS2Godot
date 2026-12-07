using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>
/// Inbound UserSkinColor (RecvOp 0x30, commonfiles/opcodes.h:56): CSceneStateGame::OnUserSkinColor (@0x141717340,
/// scenestategame.cpp:3239-3258). Wire: i32 player object id, then two i32 colours (each 0xAARRGGBB, FUN_141b6dea0
/// @0x141b6dea0, util.cpp:245). The client ends after the second colour without a length check, so the body is read as that
/// and nothing after it is looked at.
/// </summary>
public sealed record UserSkinColor(int ObjectId, int Color0, int Color1)
{
    public static UserSkinColor Read(ByteReader r) => new(r.ReadInt(), r.ReadInt(), r.ReadInt());

    /// <summary>FUN_141b6dea0 (@0x141b6dea0, util.cpp:245): unpacks 0xAARRGGBB into Rgba(B, G, R, A).</summary>
    public static Rgba UnpackRgb(int argb) => new((byte)argb, (byte)(argb >> 8), (byte)(argb >> 16), (byte)(argb >> 24));

    /// <summary>The two skin colours unpacked as <see cref="SkinColor"/> (Primary = Color0, Secondary = Color1).</summary>
    public SkinColor Skin => new(UnpackRgb(Color0), UnpackRgb(Color1));
}
