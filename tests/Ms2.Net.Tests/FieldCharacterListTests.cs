using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>CharacterList on the game connection (CSceneStateGame::OnCharacterList @0x141731b20, scenestategame.cpp:6509-6529):
/// the mode byte, the i32 result for mode 7 only, nothing else read.</summary>
public class FieldCharacterListTests
{
    static ByteReader R(System.Action<ByteWriter> f) { var w = new ByteWriter(); f(w); return new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray()); }

    [Test]
    public void ModeSevenReadsTheResultAndLeavesTheRest()
    {
        // the server's answer to the name change item: the result, the character and its new name
        var r = R(w => { w.WriteByte((byte) CharacterListCommand.NameChanged); w.WriteInt(1); w.WriteLong(0x0102030405060708); w.WriteUnicodeString("Parry"); });
        var m = FieldCharacterList.Read(r);
        Assert.That((m.Mode, m.Result), Is.EqualTo(((byte) 7, 1)));
        Assert.That(r.Available, Is.EqualTo(8 + 2 + 2 * "Parry".Length), "the character id and the name are not read");
    }

    [Test]
    public void OtherModesReadOnlyTheMode()
    {
        var r = R(w => { w.WriteByte((byte) CharacterListCommand.EndList); w.WriteBool(true); });
        var m = FieldCharacterList.Read(r);
        Assert.That((m.Mode, m.Result), Is.EqualTo(((byte) CharacterListCommand.EndList, 0)));
        Assert.That(r.Available, Is.EqualTo(1));
    }
}
