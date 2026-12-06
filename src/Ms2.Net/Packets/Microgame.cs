// Inbound 0x114 Microgame (GMS2 0x116): OnMicrogamePacket @0x140b73cc0 (microgamemanagercli.cpp:122). Outbound Microgame 0xA8 (GMS2 0xA9).
using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>
/// Inbound Microgame: u16 sub type. The client tries the rock paper scissors switch (FUN_140b73d60 @0x140b73d60) and then the couple
/// dance switch (FUN_140b751b0 @0x140b751b0, which reads an i32 value before its switch); a sub type neither knows asserts, and
/// is read here as <see cref="MicrogameUnknown"/>.
/// </summary>
public abstract record MicrogameMessage(ushort Sub)
{
    public const ushort RpsBanner = 0, RpsRequest = 1, RpsAccepted = 2, RpsDeclined = 3, RpsReset = 4, RpsRequestStale = 5, RpsFailed = 6,
        RpsRewards = 10, RpsCard = 0xb, RpsRequestSent = 0xc;
    public const ushort DanceBanner = 0xd, DanceRequest = 0xe, DanceAccepted = 0xf, DanceRequestSent = 0x10, DanceDeclined = 0x11,
        DanceStart = 0x12, DanceCancelled = 0x13, DanceFailed = 0x14, DanceAnswer = 0x16;

    /// <summary>Reads one packet. <paramref name="danceMaxRound"/> is the running CoupleDanceContext's m_maxRound: the start sub type reads
    /// that many stage shorts (the client reads none, and asserts, with no context).</summary>
    public static MicrogameMessage Read(ByteReader r, int danceMaxRound = 0)
    {
        ushort sub = (ushort)r.ReadShort();
        switch (sub)
        {
            case RpsBanner: return new RpsBannerMessage();
            case RpsRequest: return new RpsRequestReceived(r.ReadLong());
            case RpsAccepted: return new RpsAcceptedMessage(r.ReadLong());
            case RpsDeclined: return new RpsDeclinedMessage(r.ReadLong());
            case RpsReset: return new RpsResetMessage();
            case RpsRequestStale: return new RpsRequestStaleMessage(r.ReadLong());
            case RpsFailed: { long actor = r.ReadLong(); return new RpsFailedMessage(actor, r.ReadByte()); }
            case RpsRewards: return RpsRewardList.ReadBody(r);
            case RpsCard: { byte mode = r.ReadByte(), card = r.ReadByte(); return new RpsCardPlayed(mode, card, r.ReadByte()); }
            case RpsRequestSent: return new RpsRequestSentMessage(r.ReadLong());
        }
        if (sub is DanceBanner or DanceRequest or DanceAccepted or DanceRequestSent or DanceDeclined or DanceStart or DanceCancelled
            or DanceFailed or DanceAnswer)
        {
            int value = r.ReadInt();
            switch (sub)
            {
                case DanceBanner: return new DanceBannerMessage(value);
                case DanceRequest: return new DanceRequestReceived(value, r.ReadLong());
                case DanceAccepted: return new DanceAcceptedMessage(value, r.ReadLong());
                case DanceRequestSent: return new DanceRequestSentMessage(value, r.ReadLong());
                case DanceDeclined: return new DanceDeclinedMessage(value, r.ReadLong());
                case DanceCancelled: return new DanceCancelledMessage(value, r.ReadLong());
                case DanceFailed: { long actor = r.ReadLong(); return new DanceFailedMessage(value, actor, r.ReadByte()); }
                case DanceStart:
                {
                    var stages = new ushort[Math.Max(danceMaxRound, 0)];
                    for (int i = 0; i < stages.Length; i++) stages[i] = (ushort)r.ReadShort();
                    return new DanceStartMessage(value, stages);
                }
                default:
                {
                    byte time = r.ReadByte(), flag = r.ReadByte();
                    ushort a = (ushort)r.ReadShort();
                    return new DanceAnswerMessage(value, time, flag != 0, a, (ushort)r.ReadShort());
                }
            }
        }
        return new MicrogameUnknown(sub);
    }
}

/// <summary>Sub 0: the RPS banner (state 0x3b with banner id 1).</summary>
public sealed record RpsBannerMessage() : MicrogameMessage(RpsBanner);
/// <summary>Sub 1: i64 the challenger's id (a request received).</summary>
public sealed record RpsRequestReceived(long Target) : MicrogameMessage(RpsRequest);
/// <summary>Sub 2: i64 the partner that accepted.</summary>
public sealed record RpsAcceptedMessage(long Target) : MicrogameMessage(RpsAccepted);
/// <summary>Sub 3: i64 the partner that declined.</summary>
public sealed record RpsDeclinedMessage(long Target) : MicrogameMessage(RpsDeclined);
/// <summary>Sub 4: ResetRound.</summary>
public sealed record RpsResetMessage() : MicrogameMessage(RpsReset);
/// <summary>Sub 5: i64 the challenger whose request box went stale.</summary>
public sealed record RpsRequestStaleMessage(long Target) : MicrogameMessage(RpsRequestStale);
/// <summary>Sub 6: i64 actor, u8 why (0..3 or another).</summary>
public sealed record RpsFailedMessage(long Actor, byte Why) : MicrogameMessage(RpsFailed);
/// <summary>Sub 0xb: u8 mode, u8 card, u8 pick (StateMicroGameRps::PlayCard).</summary>
public sealed record RpsCardPlayed(byte Mode, byte Card, byte Pick) : MicrogameMessage(RpsCard);
/// <summary>Sub 0xc: i64 the partner the own request was sent to.</summary>
public sealed record RpsRequestSentMessage(long Target) : MicrogameMessage(RpsRequestSent);

/// <summary>Sub 10: i32 n x (i32 item id, u16 grade). The client reads it only with the reward notify dialog 0x4e5d open.</summary>
public sealed record RpsRewardList(IReadOnlyList<(int ItemId, ushort Grade)> Items) : MicrogameMessage(RpsRewards)
{
    internal static RpsRewardList ReadBody(ByteReader r)
    {
        int n = r.ReadInt();
        var items = new List<(int, ushort)>();
        for (int i = 0; i < n; i++) { int id = r.ReadInt(); items.Add((id, (ushort)r.ReadShort())); }
        return new RpsRewardList(items);
    }
}

/// <summary>Sub 0xd: i32 value, the couple dance banner (state 0x3b with banner id 2).</summary>
public sealed record DanceBannerMessage(int Value) : MicrogameMessage(DanceBanner);
/// <summary>Sub 0xe: i32 the event id, i64 the challenger.</summary>
public sealed record DanceRequestReceived(int Value, long Target) : MicrogameMessage(DanceRequest);
/// <summary>Sub 0xf: i32 value, i64 the partner that accepted.</summary>
public sealed record DanceAcceptedMessage(int Value, long Target) : MicrogameMessage(DanceAccepted);
/// <summary>Sub 0x10: i32 value, i64 the partner the own request went to.</summary>
public sealed record DanceRequestSentMessage(int Value, long Target) : MicrogameMessage(DanceRequestSent);
/// <summary>Sub 0x11: i32 value, i64 the partner that declined.</summary>
public sealed record DanceDeclinedMessage(int Value, long Target) : MicrogameMessage(DanceDeclined);
/// <summary>Sub 0x13: i32 value (the event id), i64 the challenger that cancelled.</summary>
public sealed record DanceCancelledMessage(int Value, long Target) : MicrogameMessage(DanceCancelled);
/// <summary>Sub 0x14: i32 value, i64 actor, u8 why.</summary>
public sealed record DanceFailedMessage(int Value, long Actor, byte Why) : MicrogameMessage(DanceFailed);
/// <summary>Sub 0x12: i32 value, then maxRound x u16 stages (StateMicroGameCoupleDance::FUN_140b89510).</summary>
public sealed record DanceStartMessage(int Value, IReadOnlyList<ushort> Stages) : MicrogameMessage(DanceStart);
/// <summary>Sub 0x16: i32 value, u8 time, u8 flag, u16 a, u16 b (StateMicroGameCoupleDance::FUN_140b89880).</summary>
public sealed record DanceAnswerMessage(int Value, byte Time, bool Flag, ushort A, ushort B) : MicrogameMessage(DanceAnswer);

/// <summary>A sub type neither switch handles.</summary>
public sealed record MicrogameUnknown(ushort Type) : MicrogameMessage(Type);

/// <summary>Outbound Microgame (SendOp 0xA8; GMS2 0xA9): u16 sub type, then the body.</summary>
public abstract record MicrogameSend(ushort Sub) : IOutPacket
{
    public Outbound Op => Outbound.Microgame;
    public virtual void Write(ByteWriter w) => w.WriteShort((short)Sub);
}

/// <summary>Sub 1 (UIBannerEventListenerRpsGame::vfunc_1 @0x140bac2f0): i64 the target. The challenge from the banner.</summary>
public sealed record RpsChallenge(long Target) : MicrogameSend(1)
{
    public override void Write(ByteWriter w) { base.Write(w); w.WriteLong(Target); }
}
/// <summary>Sub 2 (UIMessageBox::HandleRpsGameRequestButton @0x1419ffb20): i64 the challenger, the request box accepted.</summary>
public sealed record RpsAccept(long Target) : MicrogameSend(2)
{
    public override void Write(ByteWriter w) { base.Write(w); w.WriteLong(Target); }
}
/// <summary>Sub 3 (the same handler): i64 the challenger, the request box declined.</summary>
public sealed record RpsDecline(long Target) : MicrogameSend(3)
{
    public override void Write(ByteWriter w) { base.Write(w); w.WriteLong(Target); }
}
/// <summary>Sub 5 (OnRpsWaitingBoxResult @0x140bac700): i64 the partner, the waiting box cancelled.</summary>
public sealed record RpsCancelWaiting(long Target) : MicrogameSend(5)
{
    public override void Write(ByteWriter w) { base.Write(w); w.WriteLong(Target); }
}
/// <summary>Sub 6 (FUN_140b73d60 sub 1): i64 the challenger, u8 0: the request refused with no box.</summary>
public sealed record RpsRefuse(long Target) : MicrogameSend(6)
{
    public override void Write(ByteWriter w) { base.Write(w); w.WriteLong(Target); w.WriteByte(0); }
}
/// <summary>Sub 7 (UIMicroGameRps::SendMicrogame @0x140e66600): i32 the card (0-2).</summary>
public sealed record RpsPlayCard(int Card) : MicrogameSend(7)
{
    public override void Write(ByteWriter w) { base.Write(w); w.WriteInt(Card); }
}
/// <summary>Sub 0xc (FUN_140b73d60 sub 1): i64 the challenger, the request taken without a box.</summary>
public sealed record RpsRequestAccepted(long Target) : MicrogameSend(0xc)
{
    public override void Write(ByteWriter w) { base.Write(w); w.WriteLong(Target); }
}
/// <summary>Sub 0xd (UICoupleDanceEventDialog onOpenBanner): i32 the event id.</summary>
public sealed record DanceOpenBanner(int EventId) : MicrogameSend(0xd)
{
    public override void Write(ByteWriter w) { base.Write(w); w.WriteInt(EventId); }
}
/// <summary>Sub 0xe (UIBannerEventListenerCoupleDance::vfunc_1 @0x140bac880): i32 the event id, i64 the target.</summary>
public sealed record DanceChallenge(int EventId, long Target) : MicrogameSend(0xe)
{
    public override void Write(ByteWriter w) { base.Write(w); w.WriteInt(EventId); w.WriteLong(Target); }
}
/// <summary>Sub 0xf (HandleCoupleDanceRequestButton @0x1419fff10): i32 the event id, i64 the challenger, accepted.</summary>
public sealed record DanceAccept(int EventId, long Target) : MicrogameSend(0xf)
{
    public override void Write(ByteWriter w) { base.Write(w); w.WriteInt(EventId); w.WriteLong(Target); }
}
/// <summary>Sub 0x11 (the same handler): i32 the event id, i64 the challenger, declined.</summary>
public sealed record DanceDecline(int EventId, long Target) : MicrogameSend(0x11)
{
    public override void Write(ByteWriter w) { base.Write(w); w.WriteInt(EventId); w.WriteLong(Target); }
}
/// <summary>Sub 0x10 (FUN_140b751b0 sub 0xe): i32 value, i64 the challenger, the request taken without a box.</summary>
public sealed record DanceRequestAccepted(int Value, long Target) : MicrogameSend(0x10)
{
    public override void Write(ByteWriter w) { base.Write(w); w.WriteInt(Value); w.WriteLong(Target); }
}
/// <summary>Sub 0x13 (OnCoupleDanceWaitingBoxResult @0x140bacda0): i32 the event id (0 with none), i64 the partner, the waiting cancelled.</summary>
public sealed record DanceCancelWaiting(int EventId, long Target) : MicrogameSend(0x13)
{
    public override void Write(ByteWriter w) { base.Write(w); w.WriteInt(EventId); w.WriteLong(Target); }
}
/// <summary>Sub 0x14 (FUN_140b751b0 sub 0xe): i32 value, i64 the challenger, u8 0: the request refused with no box.</summary>
public sealed record DanceRefuse(int Value, long Target) : MicrogameSend(0x14)
{
    public override void Write(ByteWriter w) { base.Write(w); w.WriteInt(Value); w.WriteLong(Target); w.WriteByte(0); }
}
/// <summary>Sub 0x15 (UIMicroGameCoupleDance::SendDanceSelection @0x140e64c00): i32 the event id, u8 the round, i16 the dance picked.</summary>
public sealed record DanceSelect(int EventId, byte Round, short Dance) : MicrogameSend(0x15)
{
    public override void Write(ByteWriter w) { base.Write(w); w.WriteInt(EventId); w.WriteByte(Round); w.WriteShort(Dance); }
}
/// <summary>Sub 0x19 (FUN_140bfdf60 @0x140bfdf60): i32 the event id, i32 the reward step claimed.</summary>
public sealed record DanceClaimReward(int EventId, int Step) : MicrogameSend(0x19)
{
    public override void Write(ByteWriter w) { base.Write(w); w.WriteInt(EventId); w.WriteInt(Step); }
}
/// <summary>Sub 0 from the rock paper scissors window's banner button (UIRpsEventDialog::vfunc_28 "onOpenBanner" @0x140e82a30,
/// uirpseventdialog.cpp:230-239): u16 0 and nothing else; sent only while the avatar stands in the game's ready state.</summary>
public sealed record RpsOpenBannerRequest() : MicrogameSend(Mode)
{
    public const ushort Mode = 0;
}
/// <summary>Sub 10 from the rock paper scissors window's reward button (UIRpsEventDialog::RequestReward @0x140e83fa0,
/// uirpseventdialog.cpp:457-470): u16 10, i32 the reward row's index; sent only when the play count (user value 0x708) reaches the row's count.</summary>
public sealed record RpsRewardRequest(int Index) : MicrogameSend(Mode)
{
    public const ushort Mode = 10;
    public override void Write(ByteWriter w) { base.Write(w); w.WriteInt(Index); }
}
