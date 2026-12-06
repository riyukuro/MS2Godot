using System.Numerics;
using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>
/// The fishing state of CFishingManager (fishingmanager.cpp): the fishing flag, the rod's uid (m_uidRod), the cubes of the float's cells
/// (m_cubes, CFishCube records the Fishing packet's mode 4 sends), the bite (m_bGreat, m_nBiteEnd) and the auto fishing flag. The Fishing
/// packet's modes are applied by <see cref="Apply"/> (FUN_140cd9840 @0x140cd9840, :546) and the per-frame decisions of Update (@0x140cdb920,
/// :928) are <see cref="Tick"/>; the sends, notices and the float dialog are the session's and the HUD's.
/// </summary>
public sealed class FishingState
{
    /// <summary>The common string ids of mode 2's error codes (FUN_140cd9840 :730-760); a code without one shows nothing.</summary>
    public static int ErrorStringId(int code) => code switch
    {
        5 => 0xbdd, 1 => 0xbde, 2 => 0xbdf, 3 => 0xbe0, 4 => 0xbe1, 9 => 0xbe2, 6 => 0xbe3, 7 => 0xbe5, 8 => 0xbe6, _ => 0,
    };

    /// <summary>The float's cell is one of these a 150 grid of the point under the float (FUN_140cd85e0).</summary>
    public const float CellSize = 150f, FloatDrop = 75f;

    readonly Dictionary<int, FishingMessage.Cube> cubes = new();
    public bool Fishing { get; private set; }
    public long RodUid { get; private set; }
    public bool Great { get; private set; }
    /// <summary>m_nBiteEnd: the server tick the bite ends at; 0 when none.</summary>
    public int BiteEnd { get; private set; }
    public bool AutoFishing { get; private set; }
    /// <summary>The own fishing guide's last position (the float), null while there is no guide.</summary>
    public Vector3? FloatPosition;

    public IReadOnlyDictionary<int, FishingMessage.Cube> Cubes => cubes;

    /// <summary>FUN_140cd85e0: the cell key of the float: the point 75 below it, each axis (int)(p / 150) and the low byte packed.</summary>
    public static int CellKey(Vector3 p) =>
        ((int)(p.X / CellSize) & 0xff) | (((int)(p.Y / CellSize) & 0xff) << 8) | (((int)(p.Z / CellSize) & 0xff) << 16);

    /// <summary>FUN_140cdc950 (@0x140cdc950): the cell key of the own guide's float; 0 without a guide.</summary>
    public int FloatCell => FloatPosition is { } p ? CellKey(p - new Vector3(0, 0, FloatDrop)) : 0;

    /// <summary>The fish line's wait timer (Unk_FishLine, fishingmanager.cpp:292, :361) and the result timer (:1384).</summary>
    public const int WaitTimerMs = 1000, ResultTimerMs = 2000;

    /// <summary>
    /// FishingAction::vfunc_1 (FUN_140cdb250 @0x140cdb250, :867-889): a cube with a fish at the float's cell, the result timer not
    /// running, no bite pending, and the float's wait timer expired. <paramref name="waitStart"/> is the clock the float was put
    /// down or changed cell at (0: no float), <paramref name="resultStart"/> the clock of the last result (0: none).
    /// STILL-OPEN: the pc's state (0x76 / 0x77) and the guide's state (0x7a) tests, which need the fishing states' ports.
    /// </summary>
    public bool CanCast(long nowMs, long waitStart, long resultStart) =>
        Fishing && FloatPosition != null && waitStart != 0 && cubes.TryGetValue(FloatCell, out var c) && c.FishId != 0
        && !(resultStart != 0 && nowMs - resultStart < ResultTimerMs) && BiteEnd == 0 && nowMs - waitStart >= WaitTimerMs;

    /// <summary>FUN_140cdd030 (@0x140cdd030) as far as the state goes: not fishing, the bite and the rod forgotten.</summary>
    public void End()
    {
        Fishing = false;
        RodUid = 0;
        Great = false;
        BiteEnd = 0;
        AutoFishing = false;
    }

    /// <summary>The state a mode changes: 0 starts fishing with the rod (FUN_140cdce70 :Fishing = true, no bite), 1 ends, 4 fills the cubes
    /// (not appended: replaced), 7 clears the flag (the list is the book's), 8 keeps the auto flag, 9 the bite, 10 the auto flag.</summary>
    public void Apply(FishingMessage m)
    {
        switch (m)
        {
            case FishingMessage.Prepare p:
                Fishing = true;
                BiteEnd = 0;
                Great = false;
                RodUid = p.RodUid;
                break;
            case FishingMessage.Stop:
                End();
                break;
            case FishingMessage.List:
                Fishing = false;
                break;
            case FishingMessage.Cubes c:
                if (!c.Append) cubes.Clear();
                foreach (var cube in c.Items) cubes[cube.Id] = cube;
                break;
            case FishingMessage.Bite b:
                Great = b.Great;
                BiteEnd = b.EndTick;
                break;
            case FishingMessage.Result r:
                AutoFishing = r.Auto;
                break;
            case FishingMessage.AutoFishing a:
                AutoFishing = a.On;
                break;
        }
    }

    /// <summary>What Update asks for.</summary>
    public enum Step { None, OpenFloat, BiteMissed, StopFishing }

    /// <summary>
    /// Update (:928): a bite whose end has passed (BiteEnd below the server tick): without a cube at the float's cell nothing happens (and the
    /// bite stays); a great bite opens the float game over that cube (<paramref name="cube"/>), another sends mode 8 with 1
    /// (<see cref="Step.BiteMissed"/>); both end the bite. Then a rod that left the bag stops fishing (mode 1). The bite step comes first and
    /// the rod check is made again by the next call.
    /// </summary>
    public Step Tick(int serverTick, bool rodStillThere, out FishingMessage.Cube cube)
    {
        cube = default;
        if (BiteEnd != 0 && BiteEnd < serverTick)
        {
            if (!cubes.TryGetValue(FloatCell, out cube)) return Step.None;
            BiteEnd = 0;
            return Great ? Step.OpenFloat : Step.BiteMissed;
        }
        if (RodUid != 0 && !rodStillThere) return Step.StopFishing;
        return Step.None;
    }
}
