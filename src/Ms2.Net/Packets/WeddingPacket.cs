// Inbound 0x12A Wedding (KMS 0x128, commonfiles/opcodes.h:294): CWeddingManager::OnPacket (weddingmanager.cpp:198).
using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>Unk_WeddingPartner::Read (weddingproxy.cpp:77): i64 character id, i64 account id, string name, bool online.</summary>
public readonly record struct WeddingPartner(long CharacterId, long AccountId, string Name, bool Online)
{
    public static WeddingPartner Read(ByteReader r) => new(r.ReadLong(), r.ReadLong(), r.ReadUnicodeString(), r.ReadBool());
}

/// <summary>Unk_WeddingLogList entry (weddingproxy.cpp:860): u16 type, i64 amount, i64 time.</summary>
public readonly record struct WeddingLogEntry(ushort Type, long Amount, long Time);

/// <summary>
/// WeddingProxy::Read (weddingproxy.cpp:227): i64, u8 state, i64, i64, groom, bride, i64 meso, two unicode messages, the two profile paths
/// (CInPacket::ReadUnicodeStringA, packet.cpp:537: a unicode string narrowed after the read, so u16 count + UTF-16 on the wire), i32 count and
/// count log entries. N28 is the divorce base time (GetDivorceTime), N30 the marriage time (the dialog's anniversary and day counter).
/// MessageW0/MessageA0 are the groom's (SetMessageW/SetMessageA with true), the W1/A1 pair the bride's.
/// </summary>
public sealed record WeddingProxyState(long N18, byte State, long N28, long N30, WeddingPartner Groom, WeddingPartner Bride, long Meso,
    string MessageW0, string MessageW1, string MessageA0, string MessageA1, IReadOnlyList<WeddingLogEntry> Log)
{
    public static WeddingProxyState Read(ByteReader r)
    {
        long n18 = r.ReadLong();
        byte state = r.ReadByte();
        long n28 = r.ReadLong(), n30 = r.ReadLong();
        var groom = WeddingPartner.Read(r);
        var bride = WeddingPartner.Read(r);
        long meso = r.ReadLong();
        string w0 = r.ReadUnicodeString(), w1 = r.ReadUnicodeString(), a0 = r.ReadUnicodeString(), a1 = r.ReadUnicodeString();
        int count = r.ReadInt();
        if (count < 0 || count > r.Available / 18) throw new InvalidDataException($"Wedding log count {count} with {r.Available} bytes left");
        var log = new List<WeddingLogEntry>(count);
        for (int i = 0; i < count; i++) log.Add(new WeddingLogEntry((ushort) r.ReadShort(), r.ReadLong(), r.ReadLong()));
        return new WeddingProxyState(n18, state, n28, n30, groom, bride, meso, w0, w1, a0, a1, log);
    }
}

/// <summary>WeddingHallReservationFee::ReadFrom (commonstruct_wa.cpp:436): four i64 values then the i64 total.</summary>
public readonly record struct WeddingHallFee(long V0, long V1, long V2, long V3, long Total)
{
    public static WeddingHallFee Read(ByteReader r) => new(r.ReadLong(), r.ReadLong(), r.ReadLong(), r.ReadLong(), r.ReadLong());
    /// <summary>WeddingHallReservationFee::WriteTo, the mirror of ReadFrom.</summary>
    public void Write(ByteWriter w) { w.WriteLong(V0); w.WriteLong(V1); w.WriteLong(V2); w.WriteLong(V3); w.WriteLong(Total); }
}

/// <summary>WeddingHallTicket::Read (weddingproxy.cpp:387): i64 hall sn, i32 package, i32 hall, i64 time, bool public, i64 booking account, i64 booking character, groom, bride, fee, i32 coupon.</summary>
public sealed record WeddingHallTicket(long HallSn, int PackageId, int HallId, long Time, bool Public, long BookingAccSn, long BookingCharSn,
    string Groom, string Bride, WeddingHallFee Fee, int ReservationCouponId)
{
    public static WeddingHallTicket Read(ByteReader r) => new(r.ReadLong(), r.ReadInt(), r.ReadInt(), r.ReadLong(), r.ReadBool(), r.ReadLong(), r.ReadLong(),
        r.ReadUnicodeString(), r.ReadUnicodeString(), WeddingHallFee.Read(r), r.ReadInt());

    /// <summary>WeddingHallTicket::Write (weddingproxy.cpp:372): the fields of <see cref="Read"/> in the same order.</summary>
    public void Write(ByteWriter w)
    {
        w.WriteLong(HallSn); w.WriteInt(PackageId); w.WriteInt(HallId); w.WriteLong(Time); w.WriteBool(Public);
        w.WriteLong(BookingAccSn); w.WriteLong(BookingCharSn); w.WriteUnicodeString(Groom ?? ""); w.WriteUnicodeString(Bride ?? "");
        Fee.Write(w); w.WriteInt(ReservationCouponId);
    }
}

/// <summary>
/// Inbound Wedding: u8 mode. 0 proxy, 6 propose accepted (proxy); 1 ticket + i32 count + count × (i64, i64) invited; 2 result u8; 3 propose
/// (i64 id, name); 0xD reservation request, 0xF reserve ok, 0x18 invitation (i64 id first) are tickets; 0x14 and 0x16 ticket + i64 cost;
/// 0x11 u16 reason; 0x19 i64 id; 0x1E u8 step result (3 adds a partner name); 0x1F u8; 0x27 u8 emotion result (2 adds i32, bool, bool, i32 if the
/// second bool); modes 8, 0x10, 0x13, 0x17, 0x1D, 0x23 have no body. Mode 0x1B is the guest finder's answer (UIWeddingGuestDialog::OnStrangerFound,
/// uiweddingguestdialog.cpp): i64 account id, i64 character id (0 = nobody by that name), unicode name. Only modes 0, 1 and 0x17 are recorded
/// on GMS2, the rest follow the client's handlers, feature 0x104 gate is not modelled.
/// </summary>
public sealed record WeddingPacket(byte Mode)
{
    public WeddingProxyState Proxy { get; init; }
    public WeddingHallTicket Ticket { get; init; }
    public IReadOnlyList<KeyValuePair<long, long>> Invited { get; init; } = Array.Empty<KeyValuePair<long, long>>();
    public long Id { get; init; }
    public string Name { get; init; } = "";
    public byte Result { get; init; }
    public ushort Reason { get; init; }
    public long Cost { get; init; }
    public int EmotionId { get; init; }
    public bool EmotionFlagB2D { get; init; }
    public bool EmotionFlagB2C { get; init; }
    public int EmotionValue { get; init; }
    public byte[] RawBody { get; init; } = Array.Empty<byte>();
    /// <summary>Mode 0x1B: the found character's account id (Id is not used: it is mode 3's and 0x18's) and character id.</summary>
    public long FoundAccountId { get; init; }
    public long FoundCharacterId { get; init; }

    public static WeddingPacket Read(ByteReader r)
    {
        byte mode = r.ReadByte();
        var o = new WeddingPacket(mode);
        switch (mode) {
            case 0x00: case 0x06: o = o with { Proxy = WeddingProxyState.Read(r) }; break;
            case 0x01: {
                var ticket = WeddingHallTicket.Read(r);
                int count = r.ReadInt();
                if (count < 0 || count > r.Available / 16) throw new InvalidDataException($"Wedding invited count {count} with {r.Available} bytes left");
                var list = new List<KeyValuePair<long, long>>(count);
                for (int i = 0; i < count; i++) list.Add(new KeyValuePair<long, long>(r.ReadLong(), r.ReadLong()));
                o = o with { Ticket = ticket, Invited = list };
                break;
            }
            case 0x02: case 0x1F: o = o with { Result = r.ReadByte() }; break;
            case 0x03: o = o with { Id = r.ReadLong(), Name = r.ReadUnicodeString() }; break;
            case 0x0D: case 0x0F: o = o with { Ticket = WeddingHallTicket.Read(r) }; break;
            case 0x11: o = o with { Reason = (ushort) r.ReadShort() }; break;
            case 0x14: case 0x16: o = o with { Ticket = WeddingHallTicket.Read(r), Cost = r.ReadLong() }; break;
            case 0x18: o = o with { Id = r.ReadLong(), Ticket = WeddingHallTicket.Read(r) }; break;
            case 0x19: o = o with { Id = r.ReadLong() }; break;
            case 0x1E: {
                byte result = r.ReadByte();
                o = o with { Result = result };
                if (result == 3) o = o with { Name = r.ReadUnicodeString() };
                break;
            }
            case 0x27: {
                byte result = r.ReadByte();
                o = o with { Result = result };
                if (result == 2) {
                    o = o with { EmotionId = r.ReadInt(), EmotionFlagB2D = r.ReadBool(), EmotionFlagB2C = r.ReadBool() };
                    if (o.EmotionFlagB2C) o = o with { EmotionValue = r.ReadInt() };
                }
                break;
            }
            case 0x08: case 0x10: case 0x13: case 0x17: case 0x1D: case 0x23: break;
            case 0x1B: o = o with { FoundAccountId = r.ReadLong(), FoundCharacterId = r.ReadLong(), Name = r.ReadUnicodeString() }; break;
            default: return o;
        }
        r.ExpectEnd("Wedding " + mode);
        return o;
    }
}

/// <summary>
/// SendOp::Wedding (0xBA; GMS2 0xBC) as the married couple's window writes it: mode 7 alone (UIWeddingDialog::SendWedding @0x140fc7fd0,
/// the divorce request), 0x22 with the couple message (UIWeddingPageMessage, uiweddingpage.cpp:215, a unicode string) and 0x25 with an
/// item skill's id (UIWeddingPageSkill onReceive, uiweddingpage.cpp:309, i32).
/// </summary>
public sealed record WeddingRequest(byte Mode, string Message = null, int SkillId = 0) : IOutPacket
{
    public const byte Divorce = 7, CoupleMessage = 0x22, SkillItem = 0x25;
    public Outbound Op => Outbound.Wedding;
    public void Write(ByteWriter w)
    {
        w.WriteByte(Mode);
        if (Mode == CoupleMessage) w.WriteUnicodeString(Message ?? "");
        else if (Mode == SkillItem) w.WriteInt(SkillId);
    }
}

/// <summary>WeddingGuest::Write (weddingproxy.cpp:456): i16 kind (0 guild, 1 buddy, 2 stranger), i64 account id, i64 character id, unicode name.</summary>
public readonly record struct WeddingGuest(short Kind, long AccountId, long CharacterId, string Name)
{
    public const short Guild = 0, Buddy = 1, Stranger = 2;
    public void Write(ByteWriter w) { w.WriteShort(Kind); w.WriteLong(AccountId); w.WriteLong(CharacterId); w.WriteUnicodeString(Name ?? ""); }
}

/// <summary>
/// The other SendOp::Wedding bodies the wedding windows and the manager's message boxes send (weddingmanager.cpp):
/// 0x03 + name (SendPropose, :984), 0x04 + i16 answer + i64 proposerId (OnProposeAnswer, :741), 0x05 + i64 targetId
/// (OnProposeSentAnswer, :727), 0x09 + i16 answer (OnDivorceAnswer, :480), 0x1E + u8 type + bool accept
/// (OnNicknameAnswer/OnLastStepAnswer/OnActingAnswer, :791/:812/:826), 0x1A + u64 wedding sn (SendInvitation(id)),
/// 0x1B + name (the guest finder, UIWeddingGuestDialog onFind), 0x1C + i32 count + guests (UIWeddingInvitationDialog::SendInvitation),
/// 0xD / 0x14 + ticket (+ bool coupon for 0xD) (SendReservation / SendReservationChange), 0x10 (SendReservationCancel),
/// and the answers 0xE / 0x12 / 0x11 / 0x15 + i16.
/// </summary>
public sealed record WeddingAction(byte Mode) : IOutPacket
{
    public const byte Propose = 0x03, ProposeAnswer = 0x04, ProposeCancel = 0x05, DivorceAnswer = 0x09, MutualAgree = 0x1E,
        EnterHall = 0x1A, FindGuest = 0x1B, SendInvitation = 0x1C, Reservation = 0xD, ReservationChange = 0x14, ReservationCancel = 0x10,
        ReservationAnswer = 0xE, ReservationCancelAnswer = 0x12, NoRefundAnswer = 0x11, ReservationChangeAnswer = 0x15;
    public ulong WeddingSn { get; init; }
    public long CharacterId { get; init; }
    public string Name { get; init; } = "";
    public IReadOnlyList<WeddingGuest> Guests { get; init; } = Array.Empty<WeddingGuest>();
    public WeddingHallTicket Ticket { get; init; }
    public bool Coupon { get; init; }
    public short Answer { get; init; }
    public byte AgreeType { get; init; }
    public bool AgreeAccept { get; init; }
    public Outbound Op => Outbound.Wedding;

    /// <summary>WeddingManager::SendPropose (@0x141b862d0, weddingmanager.cpp:984): u8 3, unicode target name.</summary>
    public static WeddingAction ProposeTo(string name) => new(Propose) { Name = name ?? "" };
    /// <summary>WeddingManager::OnProposeAnswer (@0x141b89bd0, weddingmanager.cpp:741): u8 4, i16 answer (1 accept, 2 decline, 6 timeout), i64 proposerId.</summary>
    public static WeddingAction ReplyPropose(short answer, long proposerId) => new(ProposeAnswer) { Answer = answer, CharacterId = proposerId };
    /// <summary>WeddingManager::OnProposeSentAnswer (@0x141b89ac0, weddingmanager.cpp:727): u8 5, i64 targetId.</summary>
    public static WeddingAction CancelPropose(long targetId) => new(ProposeCancel) { CharacterId = targetId };
    /// <summary>WeddingManager::OnDivorceAnswer (@0x141b89f40, weddingmanager.cpp:480): u8 9, i16 (0xd yes, 0xe no).</summary>
    public static WeddingAction ReplyDivorce(bool yes) => new(DivorceAnswer) { Answer = (short)(yes ? 0x0d : 0x0e) };
    /// <summary>WeddingManager::OnNicknameAnswer / OnLastStepAnswer / OnActingAnswer (weddingmanager.cpp:791,812,826): u8 0x1e, u8 type, bool accept.</summary>
    public static WeddingAction ReplyMutualAgree(byte type, bool accept) => new(MutualAgree) { AgreeType = type, AgreeAccept = accept };
    public static WeddingAction Enter(ulong sn) => new(EnterHall) { WeddingSn = sn };
    public static WeddingAction Find(string name) => new(FindGuest) { Name = name };
    public static WeddingAction Invite(IReadOnlyList<WeddingGuest> guests) => new(SendInvitation) { Guests = guests };
    /// <summary>SendReservation: the ticket carries only package, hall, time and the night byte in the public slot (weddingmanager.cpp:994).</summary>
    public static WeddingAction Reserve(int package, int hall, long time, bool night, bool coupon) =>
        new(Reservation) { Ticket = Blank(package, hall, time, night), Coupon = coupon };
    public static WeddingAction Change(int package, int hall, long time, bool night) => new(ReservationChange) { Ticket = Blank(package, hall, time, night) };
    public static WeddingAction Cancel() => new(ReservationCancel);
    public static WeddingAction Answer7Or8(byte mode, bool yes) => new(mode) { Answer = mode switch
    {
        ReservationAnswer => (short)(yes ? 7 : 8),
        ReservationCancelAnswer or NoRefundAnswer => (short)(yes ? 9 : 10),
        _ => (short)(yes ? 0xB : 0xC),
    } };

    static WeddingHallTicket Blank(int package, int hall, long time, bool night) =>
        new(0, package, hall, time, night, 0, 0, "", "", default, 0);

    public void Write(ByteWriter w)
    {
        w.WriteByte(Mode);
        switch (Mode)
        {
            case Propose: w.WriteUnicodeString(Name ?? ""); break;
            case ProposeAnswer: w.WriteShort(Answer); w.WriteLong(CharacterId); break;
            case ProposeCancel: w.WriteLong(CharacterId); break;
            case DivorceAnswer: w.WriteShort(Answer); break;
            case MutualAgree: w.WriteByte(AgreeType); w.WriteBool(AgreeAccept); break;
            case EnterHall: w.WriteLong((long)WeddingSn); break;
            case FindGuest: w.WriteUnicodeString(Name ?? ""); break;
            case SendInvitation:
                w.WriteInt(Guests.Count);
                foreach (var g in Guests) g.Write(w);
                break;
            case Reservation: Ticket.Write(w); w.WriteBool(Coupon); break;
            case ReservationChange: Ticket.Write(w); break;
            case ReservationAnswer: case ReservationCancelAnswer: case NoRefundAnswer: case ReservationChangeAnswer: w.WriteShort(Answer); break;
        }
    }
}
