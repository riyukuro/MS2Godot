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

    /// <summary>The float's cell is the cube cell (<see cref="CubeCell"/>) of the point this far under the float (FUN_140cdc950).</summary>
    public const float FloatDrop = 75f;
    /// <summary>CFieldData::FUN_140374410 (@0x140374410, fielddata.cpp:637): m_nMapType 3 refuses fishing (notice 0xbe6).</summary>
    public const int NoFishingMapType = 3;
    /// <summary>FUN_1408a01e0 (@0x1408a01e0, ugcmapdata_1.cpp:100): CubeType "Fluid" is 0x40 (fishing water cube).</summary>
    public const int FluidCubeKind = 0x40;
    /// <summary>Common string notice ids of CFishingManager::FUN_140cdae30 (@0x140cdae30, fishingmanager.cpp:792-825).</summary>
    public const int NoticeInvalidCube = 0xbdd, NoticeNoWater = 0xbde, NoticeInvalidItem = 0xbdf, NoticeRide = 0xbe4, NoticeNoFishingField = 0xbe6;

    /// <summary>
    /// CFishingManager::CanFishInCurrentState (@0x140cdc810, fishingmanager.cpp:1186-1220): StateIdle (1) except sub states
    /// 6..9, StateWalk (2), StateEmotion (0xb), StateEmotionIdle (0xf), or StateRide (0x21) with the ridee in state 1 or 2.
    /// </summary>
    public static bool CanFishInState(int stateId, int subStateId, int rideeStateId = 0)
    {
        if (stateId == 1) return subStateId is not (6 or 7 or 8 or 9);
        if (stateId is 2 or 0xb or 0xf) return true;
        if (stateId == 0x21) return rideeStateId is 1 or 2;
        return false;
    }

    /// <summary>
    /// CFishingManager::FUN_140cdd7b0 (@0x140cdd7b0, fishingmanager.cpp:1426-1483): searches the 7x7 cells around the player's
    /// cell (offset 75 cm down, then +/-75 cm on X/Y by sign) in the facing quadrant for an open-top Fluid (0x40) cube within
    /// 0..2 cells below kBase.z. <paramref name="cubeKindAt"/> returns the cube's <see cref="CubeTraits.Kind"/> or null when empty.
    /// </summary>
    public static bool HasFishingSpot(Vector3 pcPos, float rotZDeg, Func<(int X, int Y, int Z), int?> cubeKindAt)
    {
        if (cubeKindAt == null) return false;
        var at = new Vector3(pcPos.X, pcPos.Y, pcPos.Z - FloatDrop);
        var ahead = new Vector3(at.X > 0f ? FloatDrop : -FloatDrop, at.Y > 0f ? FloatDrop : -FloatDrop, 0f);
        var baseCell = CubeCell.Of(at + ahead);
        float rot = rotZDeg % 360f;
        if (rot < 0f) rot += 360f;
        bool sideAxis = (45f < rot && rot <= 135f) || (225f < rot && rot <= 315f);
        for (int i = 0; i < 7; i++)
        {
            for (int j = 0; j < 7; j++)
            {
                if (sideAxis) { if (j == 0 || j == 6) continue; }
                else { if (i == 0 || i == 6) continue; }

                if (!((rot <= 315f && 45f < rot) || j < 3)) continue;
                else if (!(rot <= 45f || 135f < rot || 3 < i)) continue;
                else if (!(rot <= 135f || 225f < rot || 3 < j)) continue;
                else if (!(rot <= 225f || 315f < rot || i < 3)) continue;

                int cx = baseCell.X - 3 + i;
                int cy = baseCell.Y - 3 + j;
                if (cubeKindAt((cx, cy, baseCell.Z + 1)) != null) continue;
                for (int n = 0; n < 3; n++)
                {
                    if (cubeKindAt((cx, cy, baseCell.Z - n)) is int kind)
                    {
                        if (kind == FluidCubeKind) return true;
                        break;
                    }
                }
            }
        }
        return false;
    }

    /// <summary>
    /// CFishingManager::FUN_140cdae30 (@0x140cdae30, fishingmanager.cpp:792-831) cast prechecks in client order:
    /// no-fishing field (0xbe6), missing rod (0xbdf), state or standing ground check (0xbdd), fishing spot check (0xbde),
    /// dismount check when riding (0xbe4). Returns 0 when the cast may be sent.
    /// </summary>
    public static int CastPrecheckNotice(bool noFishingField, bool hasRod, bool stateAllows, bool groundAllows,
        bool hasSpot, bool riding, Func<bool> tryDismount)
    {
        if (noFishingField) return NoticeNoFishingField;
        if (!hasRod) return NoticeInvalidItem;
        if (!stateAllows || !groundAllows) return NoticeInvalidCube;
        if (!hasSpot) return NoticeNoWater;
        if (riding && (tryDismount == null || !tryDismount())) return NoticeRide;
        return 0;
    }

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

    /// <summary>The cell key of a point: the cube map's (FUN_1408a13d0, <see cref="CubeCell.Key(Vector3)"/>).</summary>
    public static int CellKey(Vector3 p) => CubeCell.Key(p);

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
    /// (not appended: replaced), 7 clears the flag (the list is the book's), 8 keeps the auto flag and ends the bite, 9 the bite, 10 the auto flag.</summary>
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
                BiteEnd = 0;       // OnFishingResult (:1384-1386)
                Great = false;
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
