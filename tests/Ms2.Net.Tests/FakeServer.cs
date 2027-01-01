using Maple2.PacketLib.Crypto;
using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The server half of a connection, built from the same cipher the server fork uses, so the client channel is tested against its mirror.</summary>
public sealed class FakeServer {
    public readonly MapleCipher.Encryptor Send;
    public readonly MapleCipher.Decryptor Recv;
    public readonly byte[] HelloFrame;
    public const uint Version = 2525, Block = 23;

    readonly ProtocolProfile profile;
    /// <param name="gms2">the hello says version 12 and the frames use the GMS2 opcode numbers</param>
    /// <param name="offer">a server with extensions: the offer block after the hello's 19 bytes (docs/server-extensions.md)</param>
    public FakeServer(uint siv, uint riv, bool gms2 = false, ExtensionSet? offer = null) {
        uint ver = gms2 ? 12u : Version;
        profile = gms2 ? ProtocolProfile.Gms2 : ProtocolProfile.Kms2525;
        Send = new MapleCipher.Encryptor(ver, siv, Block);
        Recv = new MapleCipher.Decryptor(ver, riv, Block);
        var w = new ByteWriter();
        w.WriteShort((short) profile.Number(Inbound.RequestVersion));
        w.WriteInt((int) ver); w.WriteInt((int) riv); w.WriteInt((int) siv); w.WriteInt((int) Block); w.WriteByte(2);
        if (offer is { } o) ExtensionBlock.Write(w, o);
        var f = Send.WriteHeader(w.Buffer, 0, w.Length); // plain, and it advances the send iv like the real server
        HelloFrame = f.Buffer.AsSpan(0, f.Length).ToArray();
    }

    short NumberOf(Inbound op) { try { return (short) profile.Number(op); } catch (KeyNotFoundException) { return (short) op; } }   // an opcode the profile does not list goes out raw

    public byte[] Frame(Inbound op, Action<ByteWriter> body = null) {
        var w = new ByteWriter();
        w.WriteShort(NumberOf(op));
        body?.Invoke(w);
        var e = Send.Encrypt(w);
        return e.Buffer.AsSpan(0, e.Length).ToArray();
    }

    /// <summary>A ServerEnter body that reads in this server's profile: an entry fails without one.</summary>
    public void OwnEnter(ByteWriter w) {
        w.WriteInt(7); w.WriteLong(20000000000); w.WriteShort(1); w.WriteLong(100); w.WriteLong(50); w.WriteLong(9);
        for (int i = 0; i < 14; i++) w.WriteLong(i);
        w.WriteUnicodeString("pic"); w.WriteByte(0);
        if (profile.IsGms2) w.WriteByte(0);
        w.WriteShort(1); w.WriteInt(2000001); w.WriteShort(0);
        w.WriteLong(0);
        for (int i = 0; i < (profile.IsGms2 ? 5 : 4); i++) w.WriteUnicodeString("");
    }

    public (ushort op, byte[] body) Read(byte[] frame) {
        int n = Recv.TryDecrypt(new System.Buffers.ReadOnlySequence<byte>(frame), out var r);
        Assert.That(n, Is.EqualTo(frame.Length));
        using (r) { ushort op = (ushort) r.ReadShort(); return (op, r.ReadBytes(r.Length - 2)); }
    }
}
