using Ms2.Net;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The pet opcodes on both profiles. The KMS numbers are the client's RecvOp table (commonfiles/opcodes.h: FieldAddPet 0x5A,
/// FieldRemovePet 0x5B, SyncPetTamingPoint 0x5C line 100, ResponsePet 0xCC, PetInventory 0xCE line 213, PetSkinBadge 0x108 line 265);
/// the GMS2 numbers are the upstream server's send table.</summary>
public class PetOpcodeTests {
    static readonly (Inbound Op, ushort Kms, ushort Gms2)[] PetInbound = {
        (Inbound.FieldAddPet, 0x5A, 0x5B),
        (Inbound.FieldRemovePet, 0x5B, 0x5C),
        (Inbound.SyncPetTamingPoint, 0x5C, 0x5D),
        (Inbound.ResponsePet, 0xCC, 0xCE),
        (Inbound.PetInventory, 0xCE, 0xD0),
        (Inbound.PetSkinBadge, 0x108, 0x10A),
    };

    [Test] public void EveryPetPacketHasItsNumberOnBothProfiles() {
        foreach (var (op, kms, gms2) in PetInbound) {
            Assert.That(ProtocolProfile.Kms2525.Number(op), Is.EqualTo(kms), "kms " + op);
            Assert.That(ProtocolProfile.Gms2.Number(op), Is.EqualTo(gms2), "gms2 " + op);
        }
    }

    [Test] public void ThePetPacketsAreDistinctOnEachProfile() {
        Assert.That(PetInbound.Select(p => ProtocolProfile.Kms2525.Number(p.Op)).Distinct().Count(), Is.EqualTo(PetInbound.Length));
        Assert.That(PetInbound.Select(p => ProtocolProfile.Gms2.Number(p.Op)).Distinct().Count(), Is.EqualTo(PetInbound.Length));
        var outbound = new[] { Outbound.RequestPet, Outbound.RequestPetInventory };
        Assert.That(outbound.Select(o => ProtocolProfile.Gms2.Number(o)).Distinct().Count(), Is.EqualTo(outbound.Length));
        Assert.That(outbound.Select(o => ProtocolProfile.Kms2525.Number(o)).Distinct().Count(), Is.EqualTo(outbound.Length));
    }

    [Test] public void TheGms2PetOutboundNumbers() {
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.RequestPet), Is.EqualTo((ushort) 0x79));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.RequestPetInventory), Is.EqualTo((ushort) 0x7A));
    }
}
