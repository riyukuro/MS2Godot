using System;
using System.Linq;
using Godot;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// What the six wedding windows read and where their requests go: the session's WeddingManager, friends, guild, clock and field, or,
/// without a session, what a scene check has put into <see cref="offlineWedding"/>. The windows take everything from here, so a
/// check drives the same openers a game does.
/// </summary>
public partial class HudScene
{
    internal sealed class WeddingWorld
    {
        public WeddingManagerState Manager = new();
        public BuddyBook Buddies = new();
        public GuildBook Guilds = new();
        /// <summary>GetServerTime.</summary>
        public Func<long> Now = () => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        public Func<long> CharacterId = () => 0;
        /// <summary>The picked server's id (DAT_143ab2830), which the maintenance rows are keyed on.</summary>
        public Func<int> Server = () => 0;
        /// <summary>The planner a talk is with, for its package.</summary>
        public Func<int> TalkNpc = () => 0;
        public Action EndTalk = () => { };
        public Action<IOutPacket> Send = _ => { };
        /// <summary>The request for a mission's reward goes with the quests', which has a hold of its own.</summary>
        public Action<IOutPacket> SendQuest = _ => { };
        public Func<int, bool> HasItem = _ => false;
        public Func<int, bool> HasCoupon = _ => false;
        public Func<long, bool> InField = _ => false;
        public Func<WeddingPartner, string> Portrait = _ => WeddingHallReservationDialogController.DefaultPortrait;
        public Action<BillData> ShowBill = _ => { };
        /// <summary>The halls and the wedding table; null for the data's own.</summary>
        public WeddingHallTable Halls;
        public WeddingTable Table;
    }

    /// <summary>A scene check's own wedding, when there is no session.</summary>
    static WeddingWorld offlineWedding;

    WeddingWorld liveWedding;
    Ms2Godot.Net.LiveSession liveWeddingOf;

    /// <summary>The wedding of the session, else a check's, else none.</summary>
    WeddingWorld Wedding()
    {
        if (Ms2Godot.Net.LiveSession.Instance is not { } live) return offlineWedding;
        if (liveWedding != null && ReferenceEquals(liveWeddingOf, live)) return liveWedding;
        liveWeddingOf = live;
        return liveWedding = new WeddingWorld
        {
            Manager = live.Wedding,
            Buddies = live.Buddies,
            Guilds = live.Guilds,
            Now = () => live.ServerTime,
            CharacterId = () => live.CharacterId,
            Server = () => Ms2Godot.Flow.Session.ServerId,        // scenestatemulti.cpp:552
            TalkNpc = () => live.TalkNpcDataId,
            EndTalk = live.EndTalkMode0,
            Send = live.SendBirthdayWedding,
            SendQuest = live.SendTalk,
            HasItem = id => live.FirstItemUid(id) != 0,
            HasCoupon = BagHasUsableTag,
            InField = id => live.FieldUsers().Any(u => u.CharacterId == id),
            Portrait = p => live.FieldUsers().FirstOrDefault(u => u.CharacterId == p.CharacterId) is { } u
                ? Net.ProfileImageService.Images.Path(u.CharacterId, u.Picture ?? "", true) : WeddingHallReservationDialogController.DefaultPortrait,
            ShowBill = data => ShowBill(live, data),
        };
    }

    WeddingHallTable WeddingHallsOf(WeddingWorld w) => w.Halls ?? hudModel.Tables.WeddingHalls;
    WeddingTable WeddingTableOf(WeddingWorld w) => w.Table ?? hudModel.Tables.Wedding;
}
