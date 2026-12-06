// Inbound HomeAction kind 5: UISurveyDialog::HandlePacket (@0x140eda1b0, client/ms2/uisurveydialog.cpp), reached from
// CSceneStateGame::OnHomeAction (@0x141738b40, scenestategame.cpp:8337) through the dialog 0x4f1a.
using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>
/// HomeAction u8 5, then u8 sub type 0 to 6 (HandlePacket). <c>Named</c> is the client's u8 == 1 flag that picks common string 0xc8d
/// over 0xc8e for the survey's kind label and, in the result (sub type 6), lists the voters' names after each count; so it is read
/// as the named (not anonymous) survey, from that use alone.
/// </summary>
public abstract record SurveyMessage(byte Sub) : HomeActionMessage(SurveyKind)
{
    public static HomeActionMessage Read(ByteReader r)
    {
        byte sub = r.ReadByte();
        switch (sub)
        {
            case 0: return new SurveyNone();
            case 1: { string name = r.ReadUnicodeString(); bool named = r.ReadByte() == 1; return new SurveyListing(name, named, Answers(r)); }
            case 2: { string name = r.ReadUnicodeString(); return new SurveyStopped(name, r.ReadByte() == 1); }
            case 3: { string a = r.ReadUnicodeString(); bool ka = r.ReadByte() == 1; string b = r.ReadUnicodeString(); return new SurveyChanged(a, ka, b, r.ReadByte() == 1); }
            case 4: { long owner = r.ReadLong(), id = r.ReadLong(); bool named = r.ReadByte() == 1; string text = r.ReadUnicodeString(); return new SurveyStarted(owner, id, named, text, Answers(r)); }
            case 5: return new SurveyAnswered(r.ReadUnicodeString());
            case 6: return SurveyResult.ReadBody(r);
            default: return new HomeActionOther(SurveyKind, sub);
        }
    }

    /// <summary>u8 count, then that many answer texts.</summary>
    static List<string> Answers(ByteReader r)
    {
        int count = r.ReadByte();
        var list = new List<string>(count);
        for (int i = 0; i < count; i++) list.Add(r.ReadUnicodeString());
        return list;
    }
}

/// <summary>Sub type 0 (FUN_140eda360): no data; the line "no survey" (common 0xc90).</summary>
public sealed record SurveyNone() : SurveyMessage(0);
/// <summary>Sub type 1 (FUN_140eda530): the running survey's name, its flag and its answers, as chat lines.</summary>
public sealed record SurveyListing(string Name, bool Named, List<string> Answers) : SurveyMessage(1);
/// <summary>Sub type 2 (FUN_140eda3c0): a survey ended; its name and flag.</summary>
public sealed record SurveyStopped(string Name, bool Named) : SurveyMessage(2);
/// <summary>Sub type 3 (FUN_140eda790): the two names and flags of a survey change line (0xc95 when the second is named, else 0xc96).</summary>
public sealed record SurveyChanged(string NameA, bool NamedA, string NameB, bool NamedB) : SurveyMessage(3);
/// <summary>Sub type 4 (FUN_140eda980): a survey to answer: the owner's character id, the survey id, the flag, the question and the answers.</summary>
public sealed record SurveyStarted(long Owner, long Id, bool Named, string Text, List<string> Answers) : SurveyMessage(4);
/// <summary>Sub type 5 (FUN_140edacb0): someone's name, the line 0xc98.</summary>
public sealed record SurveyAnswered(string Name) : SurveyMessage(5);

/// <summary>One answer line of a result: the answer text (null for the "no answer" row, common 0xc8f), its votes and the voters' names.</summary>
public sealed record SurveyResultRow(string Answer, int Votes, List<string> Voters);

/// <summary>Sub type 6 (FUN_140edad50): i64 survey id, the flag, the name, u8 count, then count + 1 rows: the answer text (not the
/// last row), u8 votes, and for a named survey that many voter names.</summary>
public sealed record SurveyResult(long Id, bool Named, string Name, List<SurveyResultRow> Rows) : SurveyMessage(6)
{
    internal static SurveyResult ReadBody(ByteReader r)
    {
        long id = r.ReadLong();
        bool named = r.ReadByte() == 1;
        string name = r.ReadUnicodeString();
        int count = r.ReadByte();
        var rows = new List<SurveyResultRow>(count + 1);
        for (int i = 0; i <= count; i++)
        {
            string answer = i != count ? r.ReadUnicodeString() : null;
            int votes = r.ReadByte();
            var voters = new List<string>();
            if (named)
                for (int j = 0; j < votes; j++) voters.Add(r.ReadUnicodeString());
            rows.Add(new SurveyResultRow(answer, votes, voters));
        }
        return new SurveyResult(id, named, name, rows);
    }
}

/// <summary>UISurveyDialog::SendVote (@0x140eda2b0): HomeAction u8 5, u8 5, i64 owner, i64 survey id, u8 answer index.</summary>
public sealed record SurveyVote(long Owner, long Id, byte Answer) : IOutPacket
{
    public Outbound Op => Outbound.HomeAction;
    public void Write(ByteWriter w) { w.WriteByte(5); w.WriteByte(5); w.WriteLong(Owner); w.WriteLong(Id); w.WriteByte(Answer); }
}
