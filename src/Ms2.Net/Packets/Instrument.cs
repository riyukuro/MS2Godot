using System;
using System.Numerics;
using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>
/// Inbound PlayInstrument (RecvOp 0xC7; GMS2 0xC9), CInstrumentManager::OnPacket @0x140d061b0 (instrumentmanager.cpp:334): a u8 type, then the body of that type.
/// Types the client does not act on (1 is a note; 5, 7, 11-13, 15, 16 have no branch) come back as <see cref="Other"/>.
/// </summary>
public abstract record InstrumentMessage
{
    /// <summary>Type 0: a performer's instrument program (the channel key, the owner's object id, the position, the General MIDI program and the percussion id).</summary>
    public sealed record Program(int Key, int Owner, Vector3 Position, int GmProgram, int Percussion) : InstrumentMessage;
    /// <summary>Type 1: a performer's keyboard note, the raw MIDI short message (<c>CMidiMessage::m_msg</c>).</summary>
    public sealed record Note(int Key, int Owner, int Message) : InstrumentMessage;
    /// <summary>Type 2: a performer stopped; type 4: a score performance ended (<see cref="ScoreEnded"/>, the client then runs OnPerformEnd).</summary>
    public sealed record Stop(int Key, int Owner, bool ScoreEnded) : InstrumentMessage;
    /// <summary>
    /// Type 3: a score performance starts. <see cref="Kind"/> 0 names a score file (<see cref="Text"/> is the unicode name), kind 1 carries the score text itself
    /// (an ASCII string); <see cref="StartTick"/> is the server tick the client turns into <c>start + 300 + baseTime</c>.
    /// </summary>
    public sealed record ScoreStart(byte Kind, int Key, int Owner, Vector3 Position, int StartTick, int GmProgram, int Percussion, bool Remote, string Text) : InstrumentMessage;
    /// <summary>Type 6: the ensemble was cancelled (the client sets the play dialog to mode 1 and the PC state to 0x7d).</summary>
    public sealed record EnsembleCancelled : InstrumentMessage;
    /// <summary>Type 8: a composed score item. The rest of the packet is the item's own stream (CItem::ReadFromStream), kept raw in <see cref="ItemBody"/>.</summary>
    public sealed record ScoreMade(long ItemUid, byte[] ItemBody) : InstrumentMessage
    {
        /// <summary>
        /// CInstrumentManager::OnPacket type 8 (instrumentmanager.cpp:446-455): g_143ab2a90.FindItemByUid finds the bag item and
        /// CItem::ReadFromStream reads the rest of the packet into it (the written score's title, writer and play time). Returned as a
        /// new record of the held item (<see cref="ItemReader.ReadBodyCopy"/>, the bag update's read); null when the uid is not in the
        /// bag, where the client reads nothing and raises nothing.
        /// </summary>
        public EquipItem ReadItem(Func<long, EquipItem> findBag, ProtocolProfile profile)
        {
            var held = findBag(ItemUid);
            if (held == null) return null;
            var r = new ByteReader(ItemBody);
            var it = ItemReader.ReadBodyCopy(r, held, profile);
            r.ExpectEnd("PlayInstrument.ScoreMade");
            return it;
        }
    }
    /// <summary>Type 9: a score item's number (CItem::FUN_140527320, the remaining plays).</summary>
    public sealed record ScoreValue(long ItemUid, int Value) : InstrumentMessage;
    /// <summary>Type 10: the score text of an item, for the write dialog.</summary>
    public sealed record ScoreText(long ItemUid, string Text) : InstrumentMessage;
    /// <summary>Type 14: the concert firework over a player (CommonResource +0x598 EFFECT_INSTRUMENT_CONCERT_FIREWORK; target kind 1 for
    /// yourself, 3 otherwise), the answer to the stage window's firework button (mode 14).</summary>
    public sealed record ConcertFirework(int ObjectId) : InstrumentMessage;
    /// <summary>Type 17: the compose result (0 = success is what the write dialog treats as made).</summary>
    public sealed record ComposeResult(byte Result) : InstrumentMessage;
    /// <summary>A type the client has no branch for.</summary>
    public sealed record Other(byte Type) : InstrumentMessage;

    public static InstrumentMessage Read(ByteReader r)
    {
        byte type = r.ReadByte();
        switch (type)
        {
            case 0:
            {
                int key = r.ReadInt(), owner = r.ReadInt();
                var pos = r.ReadVec3();
                int program = r.ReadInt(), percussion = r.ReadInt();
                r.ExpectEnd("PlayInstrument.Program");
                return new Program(key, owner, pos, program, percussion);
            }
            case 1:
            {
                int key = r.ReadInt(), owner = r.ReadInt(), msg = r.ReadInt();
                r.ExpectEnd("PlayInstrument.Note");
                return new Note(key, owner, msg);
            }
            case 2:
            case 4:
            {
                int key = r.ReadInt(), owner = r.ReadInt();
                r.ExpectEnd("PlayInstrument.Stop");
                return new Stop(key, owner, type == 4);
            }
            case 3:
            {
                byte kind = r.ReadByte();
                int key = r.ReadInt(), owner = r.ReadInt();
                var pos = r.ReadVec3();
                int start = r.ReadInt(), program = r.ReadInt(), percussion = r.ReadInt();
                bool remote = r.ReadBool();
                string text = kind == 0 ? r.ReadUnicodeString() : kind == 1 ? r.ReadString() : "";
                r.ExpectEnd("PlayInstrument.ScoreStart");
                return new ScoreStart(kind, key, owner, pos, start, program, percussion, remote, text);
            }
            case 6:
                r.ExpectEnd("PlayInstrument.EnsembleCancelled");
                return new EnsembleCancelled();
            case 8:
            {
                long uid = r.ReadLong();
                return new ScoreMade(uid, r.ReadBytes(r.Available));
            }
            case 9:
            {
                long uid = r.ReadLong(); int value = r.ReadInt();
                r.ExpectEnd("PlayInstrument.ScoreValue");
                return new ScoreValue(uid, value);
            }
            case 10:
            {
                long uid = r.ReadLong(); string text = r.ReadString();
                r.ExpectEnd("PlayInstrument.ScoreText");
                return new ScoreText(uid, text);
            }
            case 14:
            {
                int id = r.ReadInt();
                r.ExpectEnd("PlayInstrument.ConcertFirework");
                return new ConcertFirework(id);
            }
            case 17:
            {
                byte result = r.ReadByte();
                r.ExpectEnd("PlayInstrument.ComposeResult");
                return new ComposeResult(result);
            }
            default:
                return new Other(type);
        }
    }
}

/// <summary>
/// SendOp::PlayInstrument (0x74; GMS2 0x75), every mode the client sends (instrumentmanager.cpp, uimusicconcertdialog.cpp:285-371).
/// Modes: 0 start playing an instrument item (i64 item uid, NoteOn first note), 1 a note (the raw MIDI short message, i32), 2 stop solo play, 3 play a score
/// (i64 instrument uid, i64 score uid), 4 stop the score performance, 5 play an ensemble (i64 instrument uid, i64 score uid), 6 stop the ensemble,
/// 8 compose (the score's own stream), 10 ask for a score's text (i64 item uid), 11/12 concert confirm answers, 13/14 concert queries, 15 a concert emotion (i32).
/// </summary>
public sealed record PlayInstrumentRequest(byte Mode, long First = 0, long Second = 0, int Value = 0, byte[] Body = null) : IOutPacket
{
    public Outbound Op => Outbound.PlayInstrument;

    /// <summary>CInstrumentManager::NoteOn @0x140d073b0 mode 0: the instrument item the player starts with.</summary>
    public static PlayInstrumentRequest Start(long instrumentUid) => new(0, instrumentUid);
    /// <summary>CInstrumentManager::NoteOn / NoteOff mode 1: the raw MIDI short message.</summary>
    public static PlayInstrumentRequest Note(int message) => new(1, Value: message);
    /// <summary>CInstrumentManager::SetEnsemble(false) mode 2.</summary>
    public static PlayInstrumentRequest StopSolo() => new(2);
    /// <summary>CInstrumentManager::PlayScore @0x140d07960 mode 3.</summary>
    public static PlayInstrumentRequest PlayScore(long instrumentUid, long scoreUid) => new(3, instrumentUid, scoreUid);
    /// <summary>CInstrumentManager::StopPerform @0x140d08600 mode 4.</summary>
    public static PlayInstrumentRequest StopPerform() => new(4);
    /// <summary>CInstrumentManager::PlayEnsemble @0x140d07f00 mode 5.</summary>
    public static PlayInstrumentRequest PlayEnsemble(long instrumentUid, long scoreUid) => new(5, instrumentUid, scoreUid);
    /// <summary>CInstrumentManager::StopEnsemble @0x140d085a0 mode 6.</summary>
    public static PlayInstrumentRequest StopEnsemble() => new(6);
    /// <summary>CInstrumentManager::SendCompose @0x140d09c10 mode 8: the composed score's stream.</summary>
    public static PlayInstrumentRequest Compose(byte[] scoreStream) => new(8, Body: scoreStream);
    /// <summary>CInstrumentManager::SendScoreText @0x140d09c80 mode 10.</summary>
    public static PlayInstrumentRequest ScoreText(long itemUid) => new(10, itemUid);
    /// <summary>UIMusicConcertDialog::SendPlayInstrumentMode11/12/13/14 (0xb, 0xc, 0xd, 0xe): no body.</summary>
    public static PlayInstrumentRequest Concert(byte mode) => new(mode);
    /// <summary>UIMusicConcertDialog::SendPlayInstrumentMode15 @0x140e6ad00 mode 15: the emotion.</summary>
    public static PlayInstrumentRequest ConcertEmotion(int emotion) => new(15, Value: emotion);

    public void Write(ByteWriter w)
    {
        w.WriteByte(Mode);
        switch (Mode)
        {
            case 0: case 10: w.WriteLong(First); break;
            case 1: case 15: w.WriteInt(Value); break;
            case 3: case 5: w.WriteLong(First); w.WriteLong(Second); break;
            case 8: if (Body != null) w.WriteBytes(Body); break;
        }
    }
}

/// <summary>Inbound UgcItemTitle (RecvOp 0xFD; GMS2 0xFF), CSceneStateGame::OnUgcItemTitle @0x14173b220 (scenestategame.cpp:8524): the item's uid, its look value and title.</summary>
public sealed record UgcItemTitleMessage(long ItemUid, int Value, string Title)
{
    public static UgcItemTitleMessage Read(ByteReader r)
    {
        long uid = r.ReadLong(); int value = r.ReadInt(); string title = r.ReadUnicodeString();
        r.ExpectEnd("UgcItemTitle");
        return new UgcItemTitleMessage(uid, value, title);
    }
}
