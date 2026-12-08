using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>
/// HomeInvite (RecvOp 0xF8, GMS2 0xFA): CSceneStateGame::OnHomeInvite @0x14173a990 (scenestategame.cpp:6591), a u8 mode.
/// Mode 2 (OnHomeInviteRequest @0x14173aa10) is an invitation to someone's home: i64 the home owner's account id (what the
/// accept moves to) and the wide name. Mode 0 (OnHomeInviteResult @0x14173ad60) is the answer to an invitation sent: u8 result
/// and the wide name. Any other mode reads nothing; like the client, no check for leftover bytes.
/// </summary>
public abstract record HomeInvitePacket {
    public const byte ResultMode = 0, RequestMode = 2;

    public sealed record Request(long AccountId, string Name) : HomeInvitePacket {
        /// <summary>The log text leaves the inviter's name out.</summary>
        public override string ToString() => $"Request {{ AccountId = {AccountId} }}";
    }
    public sealed record Result(byte Code, string Name) : HomeInvitePacket {
        public override string ToString() => $"Result {{ Code = {Code} }}";
    }
    public sealed record Other(byte Mode) : HomeInvitePacket;

    public static HomeInvitePacket Read(ByteReader r) {
        byte mode = r.ReadByte();
        switch (mode) {
            case RequestMode: { long id = r.ReadLong(); return new Request(id, r.ReadUnicodeString()); }
            case ResultMode: { byte code = r.ReadByte(); return new Result(code, r.ReadUnicodeString()); }
            default: return new Other(mode);
        }
    }

    /// <summary>
    /// OnHomeInviteResult's notice: the common string id and whether it is formatted with the name (FormatStringId(id, name)
    /// through ShowSystemNotice(.., 1, 1)) or shown by id alone (FUN_141275260(id, 1, 1)); 0 for a result it shows nothing for.
    /// 1 0x880, 2 0x881, 3 0x882 (no name), 4 0x883, 5 0x884, 6 0x885, 7 0x886 (no name), 9 0x887.
    /// </summary>
    public static (int Id, bool WithName) ResultNotice(byte code) => code switch {
        1 => (0x880, true),
        2 => (0x881, true),
        3 => (0x882, false),
        4 => (0x883, true),
        5 => (0x884, true),
        6 => (0x885, true),
        7 => (0x886, false),
        9 => (0x887, true),
        _ => (0, false),
    };
}

/// <summary>
/// CSceneStateGame::SendRequestHome @0x141740200 (scenestategame.cpp:6995): RequestHome u8 0, the inviter's name
/// (WriteUnicodeString), u8 the answer. The invitation box (FUN_141740280 @0x141740280) sends 1 for yes, 6 when the box's timer
/// ran out (a timer button or the expiry) and 2 for no; OnHomeInviteRequest sends 5 straight away while home invitations are
/// refused in the options (the community block's disableHomeRequest).
/// </summary>
public sealed record HomeInviteAnswer(string Name, byte Answer) : IOutPacket {
    public const byte Accept = 1, Decline = 2, Refused = 5, TimedOut = 6;
    public Outbound Op => Outbound.RequestHome;
    public void Write(ByteWriter w) { w.WriteByte(0); w.WriteUnicodeString(Name ?? ""); w.WriteByte(Answer); }
    public override string ToString() => $"HomeInviteAnswer {{ Answer = {Answer} }}";
}

/// <summary>
/// PlayerHost (RecvOp 0x105, GMS2 0x107): CSceneStateGame::FUN_14173b5a0 (scenestategame.cpp:5086), a u8 mode; every mode is a
/// chat line of kind 0x11. Mode 0, a red envelope opened: i32 item, i32 envelope id, i32 reward item, i32 count, i32 total and
/// the opener's name. Mode 2, a share of one: bool got, then i32 item, i32 reward item, i32 count, the taker's and the owner's
/// names. Mode 3, a mass open: the name and i32 a map id. Modes 4 and 5, the extra reward's start and clear: i32 start, i32
/// end. Another mode reads nothing.
/// </summary>
public abstract record PlayerHostPacket {
    public sealed record EnvelopeOpened(int ItemId, int EnvelopeId, int RewardId, int Count, int Total, string Name) : PlayerHostPacket {
        public override string ToString() => $"EnvelopeOpened {{ ItemId = {ItemId}, EnvelopeId = {EnvelopeId}, RewardId = {RewardId}, Count = {Count}, Total = {Total} }}";
    }
    public sealed record EnvelopeShare(bool Got, int ItemId, int RewardId, int Count, string Name, string Owner) : PlayerHostPacket {
        public override string ToString() => $"EnvelopeShare {{ Got = {Got}, ItemId = {ItemId}, RewardId = {RewardId}, Count = {Count} }}";
    }
    public sealed record MassiveOpen(string Name, int MapId) : PlayerHostPacket {
        public override string ToString() => $"MassiveOpen {{ MapId = {MapId} }}";
    }
    /// <summary>Mode 4 (<paramref name="Clear"/> false) or 5 (true).</summary>
    public sealed record ExtraReward(bool Clear, uint Start, uint End) : PlayerHostPacket;
    public sealed record Other(byte Mode) : PlayerHostPacket;

    public static PlayerHostPacket Read(ByteReader r) {
        byte mode = r.ReadByte();
        switch (mode) {
            case 0: {
                int item = r.ReadInt(), envelope = r.ReadInt(), reward = r.ReadInt(), count = r.ReadInt(), total = r.ReadInt();
                return new EnvelopeOpened(item, envelope, reward, count, total, r.ReadUnicodeString());
            }
            case 2: {
                if (!r.ReadBool()) return new EnvelopeShare(false, 0, 0, 0, "", "");
                int item = r.ReadInt(), reward = r.ReadInt(), count = r.ReadInt();
                string name = r.ReadUnicodeString();
                return new EnvelopeShare(true, item, reward, count, name, r.ReadUnicodeString());
            }
            case 3: { string name = r.ReadUnicodeString(); return new MassiveOpen(name, r.ReadInt()); }
            case 4: case 5: { uint start = (uint) r.ReadInt(); return new ExtraReward(mode == 5, start, (uint) r.ReadInt()); }
            default: return new Other(mode);
        }
    }
}

/// <summary>
/// HomeAction (RecvOp 0xEA, GMS2 0xEC): CSceneStateGame::OnHomeAction @0x141738b40 (scenestategame.cpp:8321), a u8 kind. Read
/// here: 4, a system notice (a StringIdInterface text, ShowSystemNotice(.., 3, 1)); 8 sub 0, a formatted chat line
/// (FUN_141739220: i32 string id, four wide strings, i32 a number; FormatStringId(id, s1, s2, s3, n, s0) as kind 0x14); 11, a
/// home chat line (Unk_SSGUserChat: i64 character id, wide name, u8 type, a StringIdInterface text); 12 sub 0, a notice cube's
/// text (i32 cube key, wide text, u8 type); 10, the UGC OX quiz, read by <see cref="HomeActionMessage.ReadUgcOx"/>; 14 sub 0, the
/// UGC PvP control panel (ReadPvpControl, <see cref="UgcPvpControl"/>); 5, the survey (UISurveyDialog::HandlePacket, read by
/// <see cref="SurveyMessage.Read"/>); 12 sub 1, the cube notice window's data (UIUGCCubeNoticeDialog::FUN_140faf900 @0x140faf900,
/// uiugccubenoticedialog.cpp:53); 6 sub 0, the UGC portal window's data (UIUGCPortalDialog::ReadPortal, uiugcportaldialog.cpp:120).
/// 7, the UGC ball (<see cref="UgcBallMessage"/>, scenestategame.cpp:8376-8378), with no body stays <see cref="Other"/>(7, -1).
/// The other UGC map event kinds (14's other sub types, a survey sub type above 6) belong to their own dialogs and
/// stay <see cref="Other"/> with the sub byte read when the client reads one.
/// </summary>
public abstract record HomeActionPacket {
    public sealed record Notice(StringIdText Text) : HomeActionPacket;
    public sealed record FormattedLine(int StringId, string Arg0, string Arg1, string Arg2, string Arg3, int Value) : HomeActionPacket;
    public sealed record ChatLine(long CharacterId, string Name, byte Type, StringIdText Text) : HomeActionPacket {
        public override string ToString() => $"ChatLine {{ Type = {Type} }}";
    }
    public sealed record CubeNotice(int CubeKey, string Text, byte Type) : HomeActionPacket {
        public override string ToString() => $"CubeNotice {{ CubeKey = {CubeKey}, Type = {Type} }}";
    }
    /// <summary>Kind 12 sub 1: the notice cube's settings for its edit window 0x4f51 (FUN_140faf900: i32 cube key, wide text, u8
    /// the show distance).</summary>
    public sealed record CubeNoticeEdit(int CubeKey, string Text, byte Distance) : HomeActionPacket {
        public override string ToString() => $"CubeNoticeEdit {{ CubeKey = {CubeKey}, Distance = {Distance} }}";
    }
    /// <summary>Kind 6 sub 0: the portal cube's settings for its window 0x4f1f (ReadPortal: i32 cube key, wide name, u8 trigger,
    /// u8 target type, wide target, i32 count and that many wide names of the map's other portals).</summary>
    public sealed record PortalSettings(int CubeKey, string Name, byte Trigger, byte TargetType, string Target, string[] Names) : HomeActionPacket {
        public override string ToString() => $"PortalSettings {{ CubeKey = {CubeKey}, Trigger = {Trigger}, TargetType = {TargetType}, Names = {Names.Length} }}";
    }
    /// <summary>Kind 10, the UGC OX quiz event (FUN_140dff600).</summary>
    public sealed record UgcOx(HomeActionMessage Event) : HomeActionPacket;
    /// <summary>Kind 14 sub 0, the UGC PvP control panel's six flags (OnHomeAction, scenestategame.cpp:8398).</summary>
    public sealed record UgcPvp(UgcPvpControl Control) : HomeActionPacket;
    /// <summary>Kind 5, the survey dialog's packet (UISurveyDialog::HandlePacket @0x140eda1b0, scenestategame.cpp:8337).</summary>
    public sealed record Survey(SurveyMessage Message) : HomeActionPacket;
    /// <summary>Kind 7, CUGCBallObject (ugcballobject.cpp:317-360, FUN_140dee4a0).</summary>
    public sealed record Ball(UgcBallMessage Message) : HomeActionPacket;
    /// <summary>A kind not read here; <paramref name="Sub"/> is the second byte for kinds 5, 6, 8, 12 and 14 (-1 for the others).</summary>
    public sealed record Other(byte Kind, int Sub) : HomeActionPacket;

    public static HomeActionPacket Read(ByteReader r) {
        byte kind = r.ReadByte();
        switch (kind) {
            case 4: return new Notice(StringIdText.Read(r));
            case 8: {
                byte sub = r.ReadByte();
                if (sub != 0) return new Other(kind, sub);
                int id = r.ReadInt();
                string a0 = r.ReadUnicodeString(), a1 = r.ReadUnicodeString(), a2 = r.ReadUnicodeString(), a3 = r.ReadUnicodeString();
                return new FormattedLine(id, a0, a1, a2, a3, r.ReadInt());
            }
            case 11: {
                long id = r.ReadLong();
                string name = r.ReadUnicodeString();
                byte type = r.ReadByte();
                return new ChatLine(id, name, type, StringIdText.Read(r));
            }
            case 12: {
                byte sub = r.ReadByte();
                if (sub == 1) {
                    int editKey = r.ReadInt();
                    string editText = r.ReadUnicodeString();
                    return new CubeNoticeEdit(editKey, editText, r.ReadByte());
                }
                if (sub != 0) return new Other(kind, sub);
                int key = r.ReadInt();
                string text = r.ReadUnicodeString();
                return new CubeNotice(key, text, r.ReadByte());
            }
            case HomeActionMessage.UgcOxKind: return new UgcOx(HomeActionMessage.ReadUgcOx(r));
            case UgcBallMessage.BallKind: return r.Available > 0 ? new Ball(UgcBallMessage.Read(r)) : new Other(kind, -1);
            case HomeActionMessage.UgcPvpKind: {
                byte sub = r.ReadByte();
                return sub == 0 ? new UgcPvp(UgcPvpControl.ReadBody(r)) : new Other(kind, sub);
            }
            case HomeActionMessage.SurveyKind:
                return SurveyMessage.Read(r) switch {
                    SurveyMessage m => new Survey(m),
                    var o => new Other(kind, ((HomeActionOther) o).Sub),
                };
            case 6: {
                byte sub = r.ReadByte();
                if (sub != 0) return new Other(kind, sub);
                int key = r.ReadInt();
                string name = r.ReadUnicodeString();
                byte trigger = r.ReadByte(), targetType = r.ReadByte();
                string target = r.ReadUnicodeString();
                int count = r.ReadInt();
                // Each name is at least its u16 length: a count past the bytes left is a broken packet, not an allocation.
                if (count > r.Available / 2) throw new PacketLayoutException($"portal name count {count}");
                var names = new string[Math.Max(count, 0)];
                for (int i = 0; i < names.Length; i++) names[i] = r.ReadUnicodeString();
                return new PortalSettings(key, name, trigger, targetType, target, names);
            }
            default: return new Other(kind, -1);
        }
    }
}

/// <summary>
/// HomeAction kind 7 (FUN_140dee4a0 @0x140dee4a0, ugcballobject.cpp:317-360):
/// sub 0 Add (i32 objectId, i64 owner, vec3 pos, f32 radius), sub 1 Remove (i32 objectId),
/// sub 2 Update (i32 objectId, i64 sender, vec3 pos, vec3 linVel, vec3 angVel),
/// sub 3 Hit (i32 objectId, i64 target, vec3 force, vec3 dir).
/// </summary>
public abstract record UgcBallMessage(byte Sub, int ObjectId)
{
    public const byte BallKind = 7;

    public sealed record Add(int ObjectId, long OwnerId, float X, float Y, float Z, float Radius) : UgcBallMessage(0, ObjectId);
    public sealed record Remove(int ObjectId) : UgcBallMessage(1, ObjectId);
    public sealed record Update(int ObjectId, long SenderId, float Px, float Py, float Pz, float Vx, float Vy, float Vz, float Ax, float Ay, float Az) : UgcBallMessage(2, ObjectId);
    public sealed record Hit(int ObjectId, long TargetId, float Fx, float Fy, float Fz, float Dx, float Dy, float Dz) : UgcBallMessage(3, ObjectId);
    public sealed record Other(byte SubKind) : UgcBallMessage(SubKind, 0);

    public static UgcBallMessage Read(ByteReader r)
    {
        byte sub = r.ReadByte();
        switch (sub)
        {
            case 0:
            {
                int id = r.ReadInt();
                long owner = r.ReadLong();
                float x = r.ReadFloat(), y = r.ReadFloat(), z = r.ReadFloat();
                float radius = r.ReadFloat();
                return new Add(id, owner, x, y, z, radius);
            }
            case 1:
                return new Remove(r.ReadInt());
            case 2:
            {
                int id = r.ReadInt();
                long sender = r.ReadLong();
                float px = r.ReadFloat(), py = r.ReadFloat(), pz = r.ReadFloat();
                float vx = r.ReadFloat(), vy = r.ReadFloat(), vz = r.ReadFloat();
                float ax = r.ReadFloat(), ay = r.ReadFloat(), az = r.ReadFloat();
                return new Update(id, sender, px, py, pz, vx, vy, vz, ax, ay, az);
            }
            case 3:
            {
                int id = r.ReadInt();
                long target = r.ReadLong();
                float fx = r.ReadFloat(), fy = r.ReadFloat(), fz = r.ReadFloat();
                float dx = r.ReadFloat(), dy = r.ReadFloat(), dz = r.ReadFloat();
                return new Hit(id, target, fx, fy, fz, dx, dy, dz);
            }
            default:
                return new Other(sub);
        }
    }
}

/// <summary>CUGCBallObject::vfunc_53 (@0x140dedc60, ugcballobject.cpp:258-266): HomeAction u8 7, u8 2, i32 objectId, 3x vec3.</summary>
public sealed record HomeActionBallSyncRequest(int ObjectId, float Px, float Py, float Pz,
    float Vx, float Vy, float Vz, float Ax, float Ay, float Az) : IOutPacket
{
    public Outbound Op => Outbound.HomeAction;
    public void Write(ByteWriter w)
    {
        w.WriteByte(7);
        w.WriteByte(2);
        w.WriteInt(ObjectId);
        w.WriteFloat(Px); w.WriteFloat(Py); w.WriteFloat(Pz);
        w.WriteFloat(Vx); w.WriteFloat(Vy); w.WriteFloat(Vz);
        w.WriteFloat(Ax); w.WriteFloat(Ay); w.WriteFloat(Az);
    }
}

/// <summary>CUGCBallObject::FUN_140ded420 (@0x140ded420, ugcballobject.cpp:123-129): HomeAction u8 7, u8 3, i32 objectId, vec3 force, vec3 dir.</summary>
public sealed record HomeActionBallHitRequest(int ObjectId, float Fx, float Fy, float Fz, float Dx, float Dy, float Dz) : IOutPacket
{
    public Outbound Op => Outbound.HomeAction;
    public void Write(ByteWriter w)
    {
        w.WriteByte(7);
        w.WriteByte(3);
        w.WriteInt(ObjectId);
        w.WriteFloat(Fx); w.WriteFloat(Fy); w.WriteFloat(Fz);
        w.WriteFloat(Dx); w.WriteFloat(Dy); w.WriteFloat(Dz);
    }
}
