// Inbound 0xC2 QuizEvent (GMS2 0xC4): CSceneStateGame::OnQuizEvent @0x141734b70 (scenestategame.cpp:4379) hands the packet to
// UIQuizDialog::OnQuizPacket @0x14129a930 (uiquizdialog.cpp:128).
using Maple2.PacketLib.Tools;

namespace Ms2.Net.Packets;

/// <summary>Inbound QuizEvent: u8 mode, then a mode's body. Mode 0 is a question, mode 1 its answer; the client's switch has no other
/// case, so any other mode only sets the dialog's mode and shows neither page.</summary>
public abstract record QuizEventMessage(byte Mode)
{
    public const byte QuestionMode = 0, AnswerMode = 1;

    public static QuizEventMessage Read(ByteReader r)
    {
        byte mode = r.ReadByte();
        return mode switch
        {
            QuestionMode => QuizQuestion.ReadBody(r),
            AnswerMode => QuizAnswer.ReadBody(r),
            _ => new QuizOther(mode),
        };
    }
}

/// <summary>Mode 0 (uiquizdialog.cpp:135-146): the category and the question, both through GetLocalizedText, the extra text the client
/// appends to the question, and i32 the seconds the question stays.</summary>
public sealed record QuizQuestion(string Category, string Question, string Extra, int Seconds) : QuizEventMessage(QuestionMode)
{
    internal static QuizQuestion ReadBody(ByteReader r)
    {
        string category = r.ReadUnicodeString(), question = r.ReadUnicodeString(), extra = r.ReadUnicodeString();
        return new QuizQuestion(category, question, extra, r.ReadInt());
    }
}

/// <summary>Mode 1 (uiquizdialog.cpp:148-154): bool the answer was right, the answer text (GetLocalizedText), i32 the seconds it stays.</summary>
public sealed record QuizAnswer(bool Correct, string Answer, int Seconds) : QuizEventMessage(AnswerMode)
{
    internal static QuizAnswer ReadBody(ByteReader r)
    {
        bool correct = r.ReadBool();
        string answer = r.ReadUnicodeString();
        return new QuizAnswer(correct, answer, r.ReadInt());
    }
}

/// <summary>A mode the client reads nothing for.</summary>
public sealed record QuizOther(byte OtherMode) : QuizEventMessage(OtherMode);
