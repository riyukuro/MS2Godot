using System.Buffers.Binary;

namespace Ms2Godot.Tests;

/// <summary>Copies of a file with damage that a seed picks.</summary>
static class Damaged
{
    /// <summary>One change, in one copy of four two to five: a byte, a bit, a cut, a number at the ends of its range, a stretch that is copied
    /// or filled.</summary>
    public static byte[] Copy(byte[] whole, int seed)
    {
        var r = new Random(seed);
        var b = (byte[])whole.Clone();
        int At(int room) { int m = Math.Max(1, b.Length - room); return r.Next(3) == 0 ? r.Next(Math.Min(m, 3000)) : r.Next(m); }
        for (int n = r.Next(4) == 0 ? r.Next(2, 6) : 1; n > 0 && b.Length > 8; n--)
            switch (r.Next(9))
            {
                case 0: b[At(1)] = (byte)r.Next(256); break;
                case 1: b[At(1)] ^= (byte)(1 << r.Next(8)); break;
                case 2: Array.Resize(ref b, r.Next(1, b.Length)); break;
                case 3 or 4:
                    int[] odd = [-1, int.MaxValue, int.MinValue, 0, 1, 65535, 1 << 20, 1 << 24, 1 << 28, b.Length, b.Length / 4, r.Next(64)];
                    BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(At(4)), odd[r.Next(odd.Length)]);
                    break;
                case 5:
                    float[] far = [float.NaN, float.PositiveInfinity, float.MaxValue, -1e30f, 1e9f, -1f];
                    BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(At(4)), far[r.Next(far.Length)]);
                    break;
                case 6:
                    var near = b.AsSpan(At(4), 4);
                    BinaryPrimitives.WriteInt32LittleEndian(near, BinaryPrimitives.ReadInt32LittleEndian(near) + r.Next(-3, 4));
                    break;
                case 7:
                    int len = r.Next(1, Math.Min(64, b.Length));
                    b.AsSpan(r.Next(b.Length - len + 1), len).ToArray().CopyTo(b, r.Next(b.Length - len + 1));
                    break;
                default:
                    len = r.Next(1, Math.Min(256, b.Length));
                    b.AsSpan(r.Next(b.Length - len + 1), len).Fill((byte)(r.Next(3) switch { 0 => 0, 1 => 255, _ => r.Next(256) }));
                    break;
            }
        return b;
    }
}
