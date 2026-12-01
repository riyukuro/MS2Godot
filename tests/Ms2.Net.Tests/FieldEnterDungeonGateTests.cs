using System.Numerics;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>
/// The two account session flags a field entry keeps (CSceneStateGame::OnRequestFieldEnter, scenestategame.cpp:2341-2342):
/// FUN_140930b40 (field type 2 or instance type 8, unit_14092f420_accountsessionstate.cpp:785) shuts the finder's match button,
/// and DAT_143ab2878 == 2 (uidungeoncategory.cpp:526) shuts its party search button.
/// </summary>
public class FieldEnterDungeonGateTests
{
    static RequestFieldEnter Entry(byte fieldType, byte instanceType) =>
        new(0, 2000290, fieldType, instanceType, 0, 0, Vector3.Zero, Vector3.Zero, 0);

    [TestCase((byte)0, (byte)0, false, false)]
    [TestCase((byte)1, (byte)0, false, false)]
    [TestCase((byte)2, (byte)0, true, true)]
    [TestCase((byte)0, (byte)8, true, false)]
    [TestCase((byte)2, (byte)8, true, true)]
    [TestCase((byte)0, (byte)1, false, false)]
    public void TheEntryFieldAndInstanceTypesGateTheFinder(byte fieldType, byte instanceType, bool sessionBlocks, bool searchBlocked)
    {
        var f = Entry(fieldType, instanceType);
        Assert.That(f.SessionBlocksDungeon, Is.EqualTo(sessionBlocks));
        Assert.That(f.PartySearchBlocked, Is.EqualTo(searchBlocked));
    }
}
