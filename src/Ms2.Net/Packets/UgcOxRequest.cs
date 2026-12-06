using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>
/// Outbound HomeAction (SendOp 0x90) kind 10, the UGC OX quiz event (unit_140dfef30_ugcoxevent.cpp and the quiz dialogs): u8 10,
/// u8 sub type, then the sub type's body. The sends of the dialogs are one record each below; the sub types without a body are
/// <see cref="UgcOxRequest"/> itself.
/// </summary>
public record UgcOxRequest(byte Sub) : IOutPacket
{
    public const byte Kind = 10;
    /// <summary>Sub 1, FUN_140dff2b0 @0x140dff2b0 (:211): promote the event.</summary>
    public const byte SubPromote = 1;
    /// <summary>Sub 2, RequestNewQuiz @0x140dfeeb0 (:896): ask for the create dialog's entry fees.</summary>
    public const byte SubRequestCreate = 2;
    /// <summary>Sub 3, FUN_140dff210 @0x140dff210 (:189): the create confirmation answered yes.</summary>
    public const byte SubCreateConfirmed = 3;
    /// <summary>Sub 7, SendStartQuiz (uiquizoxwelcomedialog.cpp): the host starts the quiz.</summary>
    public const byte SubStart = 7;
    /// <summary>Sub 8, FUN_140dffad0 @0x140dffad0 (:333): the host's finish confirmation answered yes.</summary>
    public const byte SubFinish = 8;
    /// <summary>Sub 9, FUN_140dffdf0 @0x140dffdf0 (:369): the host leaves the field.</summary>
    public const byte SubHostLeave = 9;
    /// <summary>Sub 0x10, the host dialog's "next" chat command (FUN_140dffeb0 @0x140dffeb0 :405).</summary>
    public const byte SubNext = 0x10;
    /// <summary>Sub 0x11, "remove_wall" (:431).</summary>
    public const byte SubRemoveWall = 0x11;
    /// <summary>Sub 0x12, "resurrect" (:441).</summary>
    public const byte SubResurrect = 0x12;

    public Outbound Op => Outbound.HomeAction;
    public virtual void Write(ByteWriter w)
    {
        w.WriteByte(Kind);
        w.WriteByte(Sub);
    }
}

/// <summary>Sub 0, FUN_140dfee10 @0x140dfee10 (:878): the create dialog's request: i64 the first value, i32 the second and the third.</summary>
public sealed record UgcOxCreateRequest(long First, int Second, int Third) : UgcOxRequest(0)
{
    public override void Write(ByteWriter w)
    {
        base.Write(w);
        w.WriteLong(First);
        w.WriteInt(Second);
        w.WriteInt(Third);
    }
}

/// <summary>Sub 5, FUN_140dff580 @0x140dff580 (:234): two i32.</summary>
public sealed record UgcOxMoveRequest(int First, int Second) : UgcOxRequest(5)
{
    public override void Write(ByteWriter w)
    {
        base.Write(w);
        w.WriteInt(First);
        w.WriteInt(Second);
    }
}

/// <summary>Sub 10, SendQuestion (uiquizhostdialog.cpp): the host's question, a string; the client sends nothing for a text that is empty after the trim.</summary>
public sealed record UgcOxQuestion(string Text) : UgcOxRequest(10)
{
    public override void Write(ByteWriter w)
    {
        base.Write(w);
        w.WriteUnicodeString(Text);
    }
}

/// <summary>Sub 0xb: a u8 answer. The select dialog's OnClickAnswer (SendAnswer, uiquizoxselectdialog.cpp) and the host's "answer" chat command (:412, 1 for "o", 0 for "x").</summary>
public sealed record UgcOxAnswer(byte Answer) : UgcOxRequest(0xb)
{
    public override void Write(ByteWriter w)
    {
        base.Write(w);
        w.WriteByte(Answer);
    }
}
