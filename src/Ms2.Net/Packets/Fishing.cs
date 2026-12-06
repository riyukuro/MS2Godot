using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>
/// Fishing (0xC4; CFishingManager::FUN_140cd9840 @0x140cd9840, fishingmanager.cpp:546), the part the Fishing Book reads: a
/// u8 mode, then 7 (the caught fish list): an i32 count of records; 8 (a catch result): i32 fish id, i32 size, u8 success,
/// u8 auto fishing, then the record when it succeeded. A record (CFishCube::FUN_1403b0bf0 @0x1403b0bf0, fishcube.cpp:74) is
/// four i32: the fish id, the total catch count (+0x1c), the big catch count (+0x20) and the best size (+0x24).
/// The other modes are fishing itself: 0 (u8 0, i64 the rod's item uid: the cast started), 1 (nothing: fishing stopped), 2 (u16
/// error code: a notice), 3 (i32 fish id, i32 exp, u16 kind, u16 level: a mastery gain notice), 4 (u8 append, i32 count, the
/// cubes: CFishCube::FUN_1403b0a40 @0x1403b0a40, fishcube.cpp:57), 5 (i32 count of i32 item id and u16 amount: the catch's
/// items), 6 (unicode name, i32 fish id, i32 count: a big fish notice), 9 (u8 great, i32 the end tick of the bite), 10 (u8
/// auto fishing), 0xb (i32 count of CFishSimulteData::Read @0x1403b0f50: seven i32). A mode the client does not read is null.
/// </summary>
public abstract record FishingMessage {
    /// <summary>One CFish record.</summary>
    public readonly record struct Record(uint Id, int TotalCount, int BigCount, uint Size);

    /// <summary>Mode 7: the whole list, which replaces the player's.</summary>
    public sealed record List(IReadOnlyList<Record> Fishes) : FishingMessage;
    /// <summary>Mode 8: a result. <see cref="Fish"/> is set when it succeeded.</summary>
    public sealed record Result(uint FishId, uint Size, bool Success, bool Auto, Record? Fish) : FishingMessage;

    /// <summary>Mode 0: the rod (an item uid) is in the hand and the line is cast (FUN_140cdce70 @0x140cdce70).</summary>
    public sealed record Prepare(long RodUid) : FishingMessage;
    /// <summary>Mode 1: fishing ends (FUN_140cdd030 @0x140cdd030).</summary>
    public sealed record Stop : FishingMessage;
    /// <summary>Mode 2: the error code of a refused request.</summary>
    public sealed record Error(int Code) : FishingMessage;
    /// <summary>Mode 3: mastery exp from a fish (kind 1 the exp only, 2 a first catch of the fish, 3 a big catch).</summary>
    public sealed record Mastery(int FishId, uint Exp, int Kind, uint Level) : FishingMessage;
    /// <summary>One CFishCube of mode 4: the cube's cell id, the fish id (+0x1c, 0: no fish), the fish size, the bite time and the rank.</summary>
    public readonly record struct Cube(int Id, int FishId, int Size, int BiteTime, ushort Rank);
    /// <summary>Mode 4: the fishing grid's cubes; not <see cref="Append"/> replaces them.</summary>
    public sealed record Cubes(bool Append, IReadOnlyList<Cube> Items) : FishingMessage;
    /// <summary>Mode 5: the items a catch gave.</summary>
    public sealed record CatchItems(IReadOnlyList<(int ItemId, int Amount)> Rewards) : FishingMessage;
    /// <summary>Mode 6: another player's big catch (the notice s_fishing_notice_bigfish).</summary>
    public sealed record PrizeFish(string Name, int FishId, int Count) : FishingMessage;
    /// <summary>One CFishSimulteData: the fish id, two counts and four values (the fourth is shown).</summary>
    public readonly record struct Simulated(int FishId, int Value1, int Value2, int Value3, int Value4, int Value5, int Value6);
    /// <summary>Mode 0xb: the simulation's table.</summary>
    public sealed record Simulate(IReadOnlyList<Simulated> Rows) : FishingMessage;
    /// <summary>Mode 9: a bite. <see cref="Great"/>: the float game follows; <see cref="EndTick"/> the server tick it ends at.</summary>
    public sealed record Bite(bool Great, int EndTick) : FishingMessage;
    /// <summary>Mode 10: auto fishing is on or off.</summary>
    public sealed record AutoFishing(bool On) : FishingMessage;

    // No end check: OnFishing (fishingmanager.cpp) reads the fields it needs and does not test the packet's end.
    public static FishingMessage Read(ByteReader r) {
        byte mode = r.ReadByte();
        switch (mode) {
            case 7: {
                int n = r.ReadInt();
                var list = new List<Record>();
                for (int i = 0; i < n; i++) list.Add(ReadRecord(r));
                return new List(list);
            }
            case 8: {
                uint id = (uint) r.ReadInt();
                uint size = (uint) r.ReadInt();
                bool ok = r.ReadByte() != 0;
                bool auto = r.ReadByte() != 0;
                Record? rec = ok ? ReadRecord(r) : null;
                return new Result(id, size, ok, auto, rec);
            }
            case 0: return new Prepare(r.ReadLong());
            case 1: return new Stop();
            case 2: return new Error((ushort) r.ReadShort());
            case 3: {
                int id = r.ReadInt();
                uint exp = (uint) r.ReadInt();
                int kind = (ushort) r.ReadShort();
                uint level = (ushort) r.ReadShort();
                return new Mastery(id, exp, kind, level);
            }
            case 4: {
                bool append = r.ReadByte() != 0;
                int n = r.ReadInt();
                var cubes = new List<Cube>();
                for (int i = 0; i < n; i++) cubes.Add(new Cube(r.ReadInt(), r.ReadInt(), r.ReadInt(), r.ReadInt(), (ushort) r.ReadShort()));
                return new Cubes(append, cubes);
            }
            case 5: {
                int n = r.ReadInt();
                var list = new List<(int, int)>();
                for (int i = 0; i < n; i++) list.Add((r.ReadInt(), (ushort) r.ReadShort()));
                return new CatchItems(list);
            }
            case 6: return new PrizeFish(r.ReadUnicodeString(), r.ReadInt(), r.ReadInt());
            case 9: return new Bite(r.ReadByte() != 0, r.ReadInt());
            case 10: return new AutoFishing(r.ReadByte() != 0);
            case 0xb: {
                int n = r.ReadInt();
                var rows = new List<Simulated>();
                for (int i = 0; i < n; i++)
                    rows.Add(new Simulated(r.ReadInt(), r.ReadInt(), r.ReadInt(), r.ReadInt(), r.ReadInt(), r.ReadInt(), r.ReadInt()));
                return new Simulate(rows);
            }
        }
        return null;
    }

    static Record ReadRecord(ByteReader r) => new((uint) r.ReadInt(), r.ReadInt(), r.ReadInt(), (uint) r.ReadInt());
}

/// <summary>
/// StateFishingData (0xFA; CSceneStateGame::OnStateFishingData @0x14173b080, scenestategame.cpp:8510): i32 the player's object id,
/// i32 the state, i32 the sub state. The player with that id (none: dropped) enters the state with a fishing state data of the
/// rod id 32000001; state 0x2d is the fishing state, 1 the idle one.
/// </summary>
public sealed record StateFishingDataPacket(int ObjectId, int State, int SubState) {
    /// <summary>The rod item id of the state data the client attaches.</summary>
    public const int RodItemId = 32000001;

    public static StateFishingDataPacket Read(ByteReader r) => new(r.ReadInt(), r.ReadInt(), r.ReadInt());
}

/// <summary>Outbound Fishing (0x73; SendOp::Fishing): u8 mode, then the mode's body. The sends of CFishingManager.</summary>
public sealed record FishingRequest(byte Mode, long RodUid = 0, bool Result = false, int Cell = 0) : IOutPacket {
    public Outbound Op => Outbound.Fishing;

    /// <summary>Mode 0: cast with the rod (FUN_140cdae30 @0x140cdae30, fishingmanager.cpp:826): u8 0, i64 the rod's item uid.</summary>
    public static FishingRequest Cast(long rodUid) => new(0, RodUid: rodUid);
    /// <summary>Mode 1: stop fishing (SendFishingMode1 @0x140cdb0a0): u8 1.</summary>
    public static FishingRequest Stop() => new(1);
    /// <summary>Mode 8: the float game's result (OnCastingFinished @0x140cdab60; the bite's timeout sends 1): u8 8, u8 result.</summary>
    public static FishingRequest Catch(bool result) => new(8, Result: result);
    /// <summary>Mode 9: the float is in the water (SendFishingMode9 @0x140cdb1e0): u8 9, i32 the float's cell.</summary>
    public static FishingRequest Start(int cell) => new(9, Cell: cell);
    /// <summary>Mode 10: the float game was lost (SendFishingMode10 @0x140cdaaa0): u8 10.</summary>
    public static FishingRequest FailMinigame() => new(10);

    public void Write(ByteWriter w) {
        w.WriteByte(Mode);
        switch (Mode) {
            case 0: w.WriteLong(RodUid); break;
            case 8: w.WriteByte((byte) (Result ? 1 : 0)); break;
            case 9: w.WriteInt(Cell); break;
        }
    }
}
