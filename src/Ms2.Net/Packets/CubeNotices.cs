using Maple2.PacketLib.Tools;

namespace Ms2.Net.Packets;

/// <summary>
/// ResponseCube 9, 0x18, 0x28 and 0x29 (CSceneStateGame::OnResponseCube, scenestategame.cpp:10291-10319, :10635-10654): u8
/// error and nothing more. Error 0 does nothing; any other error is Unk_MyPCHousingSvc::ShowBuildNotice(error).
/// </summary>
public sealed record ResponseCubeErrorOnly(byte Mode, byte Error)
{
    public const byte ModeExtendPlot = 9, ModePasscode = 0x18, ModeCheckIn = 0x28, ModeGradeReward = 0x29;

    public static bool Is(byte mode) => mode is ModeExtendPlot or ModePasscode or ModeCheckIn or ModeGradeReward;

    /// <summary>Reads after the mode byte.</summary>
    public static ResponseCubeErrorOnly Read(ByteReader r, byte mode) => new(mode, r.ReadByte());
}

/// <summary>
/// ResponseCube 0x16 (scenestategame.cpp:10301-10308): i32 plot, i32 block, u8 state, i64 value, then
/// CubeMapInformationService::SetSaleState (the same as LoadCubes mode 3's records).
/// </summary>
public sealed record ResponseCubeSaleState(int Plot, int Block, byte State, long Value)
{
    public const byte Mode = 0x16;

    /// <summary>Reads after the mode byte; the client reads no more.</summary>
    public static ResponseCubeSaleState Read(ByteReader r)
    {
        int plot = r.ReadInt(), block = r.ReadInt();
        byte state = r.ReadByte();
        return new ResponseCubeSaleState(plot, block, state, r.ReadLong());
    }
}

/// <summary>
/// ResponseCube 0x1a (scenestategame.cpp:10338-10354): no body. With a local player the client shows a type 0 box of common
/// text 0xb10 (s_home_password_user_out_chat_msg) whose button reads 0xb12, modaless, without the input block
/// (FUN_141a02460) and without the Enter answer (FUN_141a024a0(0)), its listener MyPC with tag "userOutNotice"; that answer
/// (MyPC::OnMessage, mypc.cpp:969-978) closes the box and on button 0 sends RequestMoveField u8 1.
/// </summary>
public static class ResponseCubeKickOut
{
    public const byte Mode = 0x1a;
    public const int Text = 0xb10, Button = 0xb12;
    public const string Tag = "userOutNotice";
}

/// <summary>
/// ResponseCube 0x3d (scenestategame.cpp:10821-10834): u8 error; error 100 reads u8 sub. A sub other than 0, or the flag
/// the home info load sets (CubeMapInformationService f450, FUN_1410d5ae0(1) at :10229), shows ShowBuildNotice(100)
/// (s_err_ugcmap_construct_exp_overtime) and clears the flag. Any other error reads and does nothing more.
/// </summary>
public sealed record ResponseCubeConstructExp(byte Error, byte Sub)
{
    public const byte Mode = 0x3d;
    public const byte OverTime = 100;

    /// <summary>Reads after the mode byte.</summary>
    public static ResponseCubeConstructExp Read(ByteReader r)
    {
        byte error = r.ReadByte();
        return new ResponseCubeConstructExp(error, error == OverTime ? r.ReadByte() : (byte)0);
    }

    /// <summary>Whether the notice shows, given the home info load's flag.</summary>
    public bool Shows(bool loadFlag) => Error == OverTime && (Sub != 0 || loadFlag);
}

/// <summary>
/// ResponseCube 0x47 (scenestategame.cpp:10367-10376): i32 type; 1 and 2 show system notice 0xb89, 3 0xb8a, 4 0xb8b
/// (ShowSystemNotice(GetStringCommon(id), 1, 1)); any other type shows nothing.
/// </summary>
public sealed record ResponseCubeSummonError(int Type)
{
    public const byte Mode = 0x47;

    public static ResponseCubeSummonError Read(ByteReader r) => new(r.ReadInt());

    /// <summary>The common string id the client shows, 0 for none.</summary>
    public int Notice => Type switch { 1 or 2 => 0xb89, 3 => 0xb8a, 4 => 0xb8b, _ => 0 };
}
