using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>
/// Inbound Extension ServerRestart (docs/planned-restarts.md): the restart the owner of the server announced. A kind byte follows the
/// command: 0 <see cref="RestartPlanned"/>, 1 <see cref="RestartEnded"/>, 2 <see cref="RestartDown"/>, 3 <see cref="RestartNote"/>, and on a
/// login connection 4 <see cref="ReturnProven"/>, 5 <see cref="ReturnNotNow"/>.
/// </summary>
public abstract record RestartMessage {
    /// <summary>The longest reason that is shown; a longer one is cut to it.</summary>
    public const int MaxReason = 200;
    /// <summary>The longest times that are taken as the server says them; anything longer is cut to it.</summary>
    public const int MaxDownSeconds = 24 * 3600, MaxSpreadSeconds = 3600;

    /// <summary>What an Extension packet says for a connection that agreed on <paramref name="agreed"/>: null for another command or a kind
    /// this build does not know, and null unread when the connection did not agree on it. Throws when an agreed one does not read.</summary>
    public static RestartMessage Accept(ExtensionSet agreed, RawPacket p) =>
        agreed.Has(ServerExtension.ServerRestart) && ChannelLoadAnswer.CommandOf(p) == ExtensionCommand.ServerRestart ? Read(p.Reader()) : null;

    public static RestartMessage Read(ByteReader r) {
        if (r.ReadByte() != (byte) ExtensionCommand.ServerRestart) throw new InvalidDataException("not an extension ServerRestart");
        RestartMessage m;
        switch (r.ReadByte()) {
            case 0: {
                var plan = new RestartPlanned(r.ReadBytes(ReturnNote.PlanSize), r.ReadInt(), Seconds(r, MaxDownSeconds), Seconds(r, MaxSpreadSeconds), r.ReadUnicodeString());
                if (plan.MsLeft < 0) throw new InvalidDataException($"a restart {plan.MsLeft} ms from now");
                if (!SeenText.Shows(plan.Reason)) throw new InvalidDataException("a restart with a reason that does not show");
                m = plan with { Reason = SeenText.Cut(plan.Reason, MaxReason) };
                break;
            }
            case 1: m = new RestartEnded(); break;
            case 2: m = new RestartDown(r.ReadBytes(ReturnNote.PlanSize), Seconds(r, MaxDownSeconds), Seconds(r, MaxSpreadSeconds)); break;
            case 3: m = new RestartNote(r.ReadBytes(ReturnNote.PlanSize), r.ReadBytes(ReturnNote.KeySize), r.ReadBytes(ReturnNote.NoteSize)); break;
            case 4: m = new ReturnProven(r.ReadBytes(ReturnNote.NonceSize), r.ReadBytes(ReturnNote.SignatureSize)); break;
            case 5: m = new ReturnNotNow(r.ReadByte() != 0); break;
            default: return null;
        }
        r.ExpectEnd("Extension ServerRestart");
        return m;
    }

    static int Seconds(ByteReader r, int most) {
        int s = r.ReadInt();
        return s < 0 ? throw new InvalidDataException($"a restart that lasts {s} s") : Math.Min(s, most);
    }
}

/// <summary>The server goes down in <see cref="MsLeft"/> ms (a time left, not a time of day), for about <see cref="DownSeconds"/>; the players
/// come back spread over <see cref="SpreadSeconds"/>. The same id again is the same restart moved, or its text changed.</summary>
public sealed record RestartPlanned(byte[] PlanId, int MsLeft, int DownSeconds, int SpreadSeconds, string Reason) : RestartMessage;

/// <summary>There is no restart any more.</summary>
public sealed record RestartEnded : RestartMessage;

/// <summary>The server goes down now: the connection ends after this.</summary>
public sealed record RestartDown(byte[] PlanId, int DownSeconds, int SpreadSeconds) : RestartMessage;

/// <summary>The note for the login after the restart (<see cref="ReturnNote"/>).</summary>
public sealed record RestartNote(byte[] PlanId, byte[] ServerKey, byte[] Note) : RestartMessage;

/// <summary>The login server's proof that it is the server which gave the note.</summary>
public sealed record ReturnProven(byte[] ServerNonce, byte[] Signature) : RestartMessage;

/// <summary>The login server takes no note now; <see cref="Never"/>: it knows no such restart.</summary>
public sealed record ReturnNotNow(bool Never) : RestartMessage;

/// <summary>Outbound Extension ServerRestart on a game connection, kind 0: may I have a note for this restart, for this key?</summary>
public sealed record RestartNoteRequest(byte[] PlanId, byte[] ClientKey) : IOutPacket {
    public Outbound Op => Outbound.Extension;
    public void Write(ByteWriter w) {
        w.WriteByte((byte) ExtensionCommand.ServerRestart);
        w.WriteByte(0);
        w.WriteBytes(PlanId);
        w.WriteBytes(ClientKey);
    }
}

/// <summary>Outbound Extension ServerRestart on a login connection, kind 1: who are you? The answer is signed over this number.</summary>
public sealed record ReturnAsk(byte[] PlanId, byte[] ClientNonce) : IOutPacket {
    public Outbound Op => Outbound.Extension;
    public void Write(ByteWriter w) {
        w.WriteByte((byte) ExtensionCommand.ServerRestart);
        w.WriteByte(1);
        w.WriteBytes(PlanId);
        w.WriteBytes(ClientNonce);
    }
}

/// <summary>Outbound Extension ServerRestart on a login connection, kind 2: the note and this client's signature for this login. The login packet follows.</summary>
public sealed record ReturnShown(byte[] Note, byte[] Signature) : IOutPacket {
    public Outbound Op => Outbound.Extension;
    public void Write(ByteWriter w) {
        w.WriteByte((byte) ExtensionCommand.ServerRestart);
        w.WriteByte(2);
        w.WriteBytes(Note);
        w.WriteBytes(Signature);
    }
    public override string ToString() => nameof(ReturnShown);
}
