using System.Buffers.Binary;

namespace Ms2.Net.Extended;

/// <summary>
/// 0xE011 from a server of the extended dialect: the channel another player really is on, for the name tag. Body, little endian, exactly 6
/// bytes: i32 object id (above 0), i16 channel (1 to 99). Any other body is malformed and ignored.
/// </summary>
public readonly record struct GhostTagMessage(int ObjectId, int Channel)
{
    public const ushort Op = 0xE011;
    public const int Size = 6, MostChannel = 99;

    public static bool TryRead(ReadOnlySpan<byte> body, out GhostTagMessage message)
    {
        message = default;
        if (body.Length != Size) return false;
        int id = BinaryPrimitives.ReadInt32LittleEndian(body);
        int channel = BinaryPrimitives.ReadInt16LittleEndian(body[4..]);
        if (id <= 0 || channel < 1 || channel > MostChannel) return false;
        message = new GhostTagMessage(id, channel);
        return true;
    }
}
