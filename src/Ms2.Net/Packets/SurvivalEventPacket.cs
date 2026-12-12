// Inbound SurvivalEvent (KMS 0x116, commonfiles/opcodes.h:277; GMS2 0x118). The stock KMS client registers no handler for it; the
// restored client's CSurvivalStormManager::OnPacket (maplesurvival.cpp:687-760, MS2_RECVOP_SURVIVALEVENT in maplesurvival.h) is
// the reader ported here.
using Maple2.PacketLib.Tools;

namespace Ms2.Net.Packets;

/// <summary>
/// One storm zone (the restore's SurvivalStormZone): i16 id, i16 radius, i16 step, 3 floats position, i16 preview radius, 3 floats
/// preview position. Positions are in the server's (x, y, z) space.
/// </summary>
public readonly record struct SurvivalStormZone(short Id, short Radius, short Step, float X, float Y, float Z, short PreviewRadius,
    float PreviewX, float PreviewY, float PreviewZ);

/// <summary>
/// Inbound SurvivalEvent, CSurvivalStormManager::OnPacket (restore maplesurvival.cpp:687-760): u8 mode, then per mode
/// <list type="bullet">
/// <item>0 add zone: <see cref="SurvivalStormZone"/>.</item>
/// <item>1 update zone: i16 id, float radius, 3 floats position.</item>
/// <item>2 remove zone: i16 id. 3 clear zones and 5 shrink start: nothing more.</item>
/// <item>4 shrink ready and 6 countdown: i16 seconds, read unsigned (the client's (ushort) cast).</item>
/// </list>
/// Any other mode falls to the client's empty default with the body unread (maplesurvival.cpp:757-758).
/// </summary>
public sealed record SurvivalEventPacket(byte Mode)
{
    public const byte AddZoneMode = 0, UpdateZoneMode = 1, RemoveZoneMode = 2, ClearZonesMode = 3, ShrinkReadyMode = 4,
        ShrinkStartMode = 5, CountdownMode = 6;

    /// <summary>Mode 0.</summary>
    public SurvivalStormZone Zone { get; init; }
    /// <summary>Modes 1 and 2: the zone id.</summary>
    public short ZoneId { get; init; }
    /// <summary>Mode 1: the new radius (float on the wire) and position.</summary>
    public float Radius { get; init; }
    public float X { get; init; }
    public float Y { get; init; }
    public float Z { get; init; }
    /// <summary>Modes 4 and 6: the seconds.</summary>
    public ushort Seconds { get; init; }

    public static SurvivalEventPacket Read(ByteReader r)
    {
        byte mode = r.ReadByte();
        var o = new SurvivalEventPacket(mode);
        switch (mode) {
            case AddZoneMode: {
                short id = r.ReadShort(), radius = r.ReadShort(), step = r.ReadShort();
                float x = r.ReadFloat(), y = r.ReadFloat(), z = r.ReadFloat();
                short previewRadius = r.ReadShort();
                float px = r.ReadFloat(), py = r.ReadFloat(), pz = r.ReadFloat();
                o = o with { Zone = new SurvivalStormZone(id, radius, step, x, y, z, previewRadius, px, py, pz) };
                break;
            }
            case UpdateZoneMode:
                o = o with { ZoneId = r.ReadShort(), Radius = r.ReadFloat(), X = r.ReadFloat(), Y = r.ReadFloat(), Z = r.ReadFloat() };
                break;
            case RemoveZoneMode:
                o = o with { ZoneId = r.ReadShort() };
                break;
            case ClearZonesMode:
            case ShrinkStartMode:
                break;
            case ShrinkReadyMode:
            case CountdownMode:
                o = o with { Seconds = (ushort)r.ReadShort() };
                break;
            default:
                return o;
        }
        r.ExpectEnd("SurvivalEvent " + mode);
        return o;
    }
}
