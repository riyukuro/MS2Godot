using Maple2.PacketLib.Tools;

namespace Ms2.Net.Wire;

/// <summary>A packet body a global server may write in two forms: as the global client reads it, or in the upstream server's own form.
/// Only the length tells them apart, so the body has to be the packet's last part.</summary>
static class EitherForm {
    /// <summary>Reads the body with <paramref name="client"/>; when that does not end with the packet, with <paramref name="server"/>.
    /// Where neither does, the client's form stands, with its exception or its rest.</summary>
    public static T Read<T>(ByteReader r, Func<ByteReader, T> client, Func<ByteReader, T> server) {
        int from = r.Position;
        if (Fits(r, from, client, out T v) || Fits(r, from, server, out v)) {
            r.Skip(r.Available);
            return v;
        }
        return client(r);
    }

    static bool Fits<T>(ByteReader r, int from, Func<ByteReader, T> read, out T value) {
        value = default;
        var probe = new ByteReader(r.Buffer, from);
        try { value = read(probe); return probe.Available == 0; }
        catch (Exception) { return false; }   // not this form
    }
}
