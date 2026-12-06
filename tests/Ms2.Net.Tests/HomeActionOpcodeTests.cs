using Ms2.Net;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The HomeAction send (the configurable cube's read 0xd, the notice and portal applies, the OX quiz sends) on both
/// profiles: SendOp::HomeAction 0x90 in the client's table (commonfiles/opcodes.h:449); the upstream GMS2 server reads it at
/// RecvOp.HomeAction 0x0091, and 0x90 is unhandled there.</summary>
public class HomeActionOpcodeTests {
    [Test] public void TheHomeActionSendHasItsNumberOnBothProfiles() {
        Assert.That(ProtocolProfile.Kms2525.Number(Outbound.HomeAction), Is.EqualTo((ushort) 0x90));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.HomeAction), Is.EqualTo((ushort) 0x91));
    }

    [Test] public void NoOtherGms2SendSharesItsNumber() {
        var same = Enum.GetValues<Outbound>().Where(o => o != Outbound.HomeAction && ProtocolProfile.Gms2.Has(o)
            && ProtocolProfile.Gms2.Number(o) == ProtocolProfile.Gms2.Number(Outbound.HomeAction)).ToArray();
        Assert.That(same, Is.Empty);
    }
}
