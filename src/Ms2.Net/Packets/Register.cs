using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>What became of a request for an account (extension Register, docs/server-extensions.md); the numbers are the wire's.</summary>
public enum RegisterStatus : byte {
    /// <summary>The account is there: the player logs in with it as with any other.</summary>
    Made = 0,
    /// <summary>The id has an account already.</summary>
    Taken = 1,
    /// <summary>The id or the password breaks the <see cref="RegisterRule"/> of the answer.</summary>
    NotAllowed = 2,
    /// <summary>Too many tries, or too many new accounts from this address.</summary>
    Limited = 3,
    /// <summary>The server makes no account for this player now.</summary>
    Closed = 4,
    /// <summary>No answer: whether the account was made is not known.</summary>
    Failed = 5,
}

/// <summary>The rule a refused id or password breaks; the numbers are the wire's.</summary>
public enum RegisterRule : byte { None = 0, IdLength = 1, IdCharacters = 2, PasswordLength = 3, PasswordCharacters = 4, PasswordIsId = 5 }

/// <summary>The answer to a request for an account. <paramref name="Min"/> and <paramref name="Max"/> are the limits of a length rule.</summary>
public readonly record struct RegisterAnswer(RegisterStatus Status, RegisterRule Rule = RegisterRule.None, int Min = 0, int Max = 0) {
    const byte Kind = 1;

    /// <summary>The answer an Extension packet carries on a connection that agreed on Register; null for anything else.</summary>
    public static RegisterAnswer? Accept(ExtensionSet agreed, RawPacket p) {
        if (!RegisterRequest.IsKind(agreed, p, Kind)) return null;
        try {
            var r = p.Reader();
            r.ReadByte(); r.ReadByte();
            byte status = r.ReadByte(), rule = r.ReadByte();
            int min = r.ReadShort(), max = r.ReadShort();
            r.ExpectEnd("Extension Register");
            return Of(status, rule, min, max);
        } catch (Exception) { return null; }
    }

    /// <summary>The answer of these numbers: a status this client does not know is no answer, a rule it does not know is a refusal without one.</summary>
    public static RegisterAnswer Of(int status, int rule, int min, int max) => status switch {
        (int) RegisterStatus.NotAllowed => new(RegisterStatus.NotAllowed, rule is >= 0 and <= (int) RegisterRule.PasswordIsId ? (RegisterRule) rule : RegisterRule.None, min, max),
        >= 0 and <= (int) RegisterStatus.Failed => new((RegisterStatus) status),
        _ => new(RegisterStatus.Failed),
    };
}

/// <summary>
/// Outbound Extension Register, in the place of ResponseLogin: unicode id, unicode password, unicode region, 16 bytes machine id.
/// Only on a connection that agreed on <see cref="ServerExtension.Register"/> and not on WebLogin: with that one the password goes to
/// the https address (<see cref="ReadAddress"/>) and never into a packet.
/// </summary>
public sealed record RegisterRequest(string Id, string Password, string Region, byte[] MachineId) : IOutPacket {
    public Outbound Op => Outbound.Extension;
    public void Write(ByteWriter w) {
        w.WriteByte((byte) ExtensionCommand.Register);
        w.WriteUnicodeString(Id);
        w.WriteUnicodeString(Password);
        w.WriteUnicodeString(Region);
        w.WriteBytes(MachineId);
    }

    /// <summary>Not the record's own text: that one has the password in it.</summary>
    public override string ToString() => nameof(RegisterRequest);

    internal static bool IsKind(ExtensionSet agreed, RawPacket p, byte kind) =>
        agreed.Has(ServerExtension.Register) && ChannelLoadAnswer.CommandOf(p) == ExtensionCommand.Register && p.Body.Length > 1 && p.Body[1] == kind;

    /// <summary>The https address for the request that a server with the web login sends before RequestLogin; null for anything else.</summary>
    public static string ReadAddress(ExtensionSet agreed, RawPacket p) {
        if (!IsKind(agreed, p, 0)) return null;
        try {
            var r = p.Reader();
            r.ReadByte(); r.ReadByte();
            string url = r.ReadUnicodeString();
            r.ExpectEnd("Extension Register");
            return url;
        } catch (Exception) { return null; }
    }
}
