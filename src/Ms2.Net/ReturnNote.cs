using System.Security.Cryptography;
using Ms2.Net.Packets;

namespace Ms2.Net;

/// <summary>
/// The login without a password after an announced restart (server extension ServerRestart, docs/planned-restarts.md): the note the
/// server gave for it, the server's public key, and the key pair of this client the note is for. In memory only: it is never written to
/// disk and never logged (<see cref="ToString"/> says nothing of it).
/// </summary>
public sealed class ReturnNote : IDisposable {
    public const int KeySize = 64, SignatureSize = 64, PlanSize = 16, NonceSize = 32;
    /// <summary>Version, plan, account, this client's key, the server's signature over the four.</summary>
    public const int NoteSize = 1 + PlanSize + sizeof(long) + KeySize + SignatureSize;
    const int KeyAt = 1 + PlanSize + sizeof(long);

    static ReadOnlySpan<byte> ServerLabel => "M2EX return server"u8;
    static ReadOnlySpan<byte> ClientLabel => "M2EX return client"u8;

    readonly ECDsa own;
    byte[] serverKey, note;

    /// <summary>The restart this is for.</summary>
    public byte[] PlanId { get; }
    /// <summary>This client's public key, the one in the ask for the note.</summary>
    public byte[] ClientKey { get; }
    /// <summary>The server gave its note: it can be shown after the restart.</summary>
    public bool Ready => note != null;

    /// <summary>Draws the key for the restart <paramref name="planId"/>.</summary>
    public ReturnNote(byte[] planId) {
        if (planId.Length != PlanSize) throw new ArgumentException("not a restart's id", nameof(planId));
        PlanId = planId;
        own = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var q = own.ExportParameters(false).Q;
        ClientKey = [.. q.X, .. q.Y];
    }

    public RestartNoteRequest Request() => new(PlanId, ClientKey);

    /// <summary>Takes the server's answer. False for one that is not for this restart and this key: it could not be used.</summary>
    public bool Take(RestartNote answer) {
        if (!answer.PlanId.AsSpan().SequenceEqual(PlanId) || answer.Note[0] != 1 || !answer.Note.AsSpan(1, PlanSize).SequenceEqual(PlanId)
            || !answer.Note.AsSpan(KeyAt, KeySize).SequenceEqual(ClientKey)) return false;
        serverKey = answer.ServerKey;
        note = answer.Note;
        return true;
    }

    /// <summary>Whether the server that answered is the one that gave the note: its signature is over the number this client drew for this connection.</summary>
    public bool IsServer(byte[] clientNonce, ReturnProven answer) {
        try {
            using var key = ECDsa.Create(new ECParameters {
                Curve = ECCurve.NamedCurves.nistP256,
                Q = new ECPoint { X = serverKey[..(KeySize / 2)], Y = serverKey[(KeySize / 2)..] },
            });
            byte[] said = [.. ServerLabel, .. PlanId, .. clientNonce, .. answer.ServerNonce];
            return key.VerifyData(said, answer.Signature, HashAlgorithmName.SHA256,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        }
        catch (Exception ex) when (ex is CryptographicException or ArgumentException) { return false; }   // a server key that is no point of the curve
    }

    /// <summary>The note with this client's signature for one login (<paramref name="loginType"/>: 1 the server list, 2 the characters) on one connection.</summary>
    public ReturnShown Show(byte loginType, byte[] clientNonce, byte[] serverNonce) =>
        new(note, own.SignData((byte[]) [.. ClientLabel, loginType, .. PlanId, .. clientNonce, .. serverNonce, .. serverKey], HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation));

    public void Dispose() => own.Dispose();

    public override string ToString() => Ready ? "return note" : "return note (asked)";
}

/// <summary>Why a login with a <see cref="ReturnNote"/> did not get as far as its answer.</summary>
public enum ReturnStop {
    /// <summary>The server is not open yet: ask later.</summary>
    Wait,
    /// <summary>The server knows no such restart (any more): the player logs in.</summary>
    Unknown,
    /// <summary>Whoever answers is not the server that gave the note, or no longer has the extension. Nothing was shown to it.</summary>
    OtherServer,
}

/// <summary>A login with a <see cref="ReturnNote"/> that ended before the login packet.</summary>
public sealed class ReturnStoppedException(ReturnStop why) : Exception("the return after a restart stopped: " + why) {
    public ReturnStop Why => why;
}
