using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>The reward windows the check opens: the server's packets, written as it writes them.</summary>
public partial class DungeonWindowsDriver
{
    const string RewardMovie = "dungeonRewardMovie";
    static readonly string[] rewards = ["reward", "rewardrank", "rewardraid", "rewardlost", "rewardround", "rewardgame"];

    IEnumerable<Case> Rewards() => rewards.Select(name => new Case(name, RewardMovie, () => Reward(name), () => Call("CloseDungeonReward"), OwnPlace: true));

    /// <summary>The words the movie's buttons ask for, for the log.</summary>
    static void Words(MovieDialog movie)
    {
        var host = movie.Host;
        var buttons = host.Child("m_buttonArea");
        foreach (string name in new[] { "m_closeButton", "m_partyLeaveButton" })
            GD.Print($"dungeon windows {name}: {host.Get(host.Child(name, buttons), "label")}");
    }

    /// <summary>What a finger can press on a phone's result is large enough and on the screen.</summary>
    void Fingers(Case c, DungeonResultBoard board)
    {
        double mm = PhoneUi.ScreenOf(GetWindow()).Dpi / 25.4;
        int seen = 0;
        for (int i = 0; i < board.Places.Count; i++)
        {
            var p = board.Places[i];
            if ((ResultSpot)p.Part is not (ResultSpot.Close or ResultSpot.Leave or ResultSpot.Mark or ResultSpot.Item)) continue;
            seen++;
            Vector2 from = At(Of(c), p.X, p.Y), to = At(Of(c), p.X + p.Width, p.Y + p.Height);
            Check(Math.Min(to.X - from.X, to.Y - from.Y) / mm >= LeastMm - 0.02, $"{c.Name}: {(ResultSpot)p.Part} {p.Index} is {(to - from) / (float)mm} mm");
            Check(from.X >= 0 && from.Y >= 0 && to.X <= Wanted.X && to.Y <= Wanted.Y, $"{c.Name}: {(ResultSpot)p.Part} {p.Index} leaves the screen, {from} to {to}");
        }
        GD.Print($"dungeon windows {c.Name}: {seen} places for a finger");
    }

    void Reward(string name)
    {
        var tables = Field<UiModel>("hudModel").Tables;
        var room = name == "rewardraid" ? tables.DungeonRooms.RoomList.FirstOrDefault(static r => r.GroupType == 6)
            : tables.DungeonRooms.RoomList.First(static r => r.GroupType != 6 && !r.IsLeaveAfterCloseReward);
        RoomStageDungeonCli stage = null;
        if (name == "rewardrank") (stage, room) = Ranked(tables);
        var window = (DungeonRewardWindow)Call("RewardWindow");
        var make = window.Create;
        window.Create = () =>
        {
            var c = make();
            c.GetStage = () => stage;
            return c;
        };
        try { Call("OnDungeonReward", Packet(name, (int)(room?.Id ?? 0), tables)); }
        finally { window.Create = make; }
    }

    /// <summary>A stage whose missions reached the best rank, and its room.</summary>
    static (RoomStageDungeonCli, Ms2.Formats.World.DungeonRoomData) Ranked(GameTables tables)
    {
        if (DungeonWindowsCheck.Arg("--state") == "most") return Listed(tables, int.TryParse(DungeonWindowsCheck.Arg("--objectives"), out int n) ? n : 6);
        var time = tables.DungeonMissions.All.Where(static m => m.Type == "PlayTime").MaxBy(static m => m.MaxScore);
        var deaths = tables.DungeonMissions.All.Where(static m => m.Type == "DeathCount").MaxBy(static m => m.MaxScore);
        var stages = tables.DungeonRooms.RoomList.Where(static r => !r.IsLeaveAfterCloseReward).Select(r =>
        {
            var s = new RoomStageDungeonCli((uint)r.Id, 0, true, tables.DungeonRooms, tables.DungeonMissions);
            s.OnPacket(new PacketReaderOf(w =>
            {
                w.Write((byte)0); w.Write(2);
                w.Write((int)time.Id); w.Write(time.MaxScore); w.Write(1L); w.Write(2L);
                w.Write((int)deaths.Id); w.Write(deaths.MaxScore); w.Write((short)0);
            }).Reader);
            return (s, r);
        });
        return stages.MaxBy(static x => x.s.Rank);
    }

    /// <summary>The room with the longest names among those of up to <paramref name="most"/> objectives, each with its full score.</summary>
    static (RoomStageDungeonCli, Ms2.Formats.World.DungeonRoomData) Listed(GameTables tables, int most)
    {
        var room = tables.DungeonRooms.RoomList.Where(r => r.HasMissions && r.Missions().Count <= most).MaxBy(r => r.Missions().Sum(id => tables.DungeonMissionName(id)?.Length ?? 0));
        var stage = new RoomStageDungeonCli((uint)room.Id, 0, true, tables.DungeonRooms, tables.DungeonMissions);
        var list = room.Missions().Select(id => DungeonMissionCli.Create(tables.DungeonMissions, id)).Where(static m => m != null).ToArray();
        stage.OnPacket(new PacketReaderOf(w =>
        {
            w.Write((byte)0); w.Write(list.Length);
            foreach (var m in list)
            {
                w.Write((int)m.Id); w.Write(m.MaxScore);
                if (m.Body == DungeonMissionCli.BodyKind.PlayTime) { w.Write(1L); w.Write(2L); }
                else if (m.Body == DungeonMissionCli.BodyKind.Event) w.Write((short)0);
            }
        }).Reader);
        return (stage, room);
    }

    internal static DungeonRewardPacket Packet(string name, int room, GameTables tables)
    {
        var previews = tables.RewardPreviews;
        int[] items = previews.BossIds.SelectMany(previews.GetBoss).Select(static i => i.ItemId).Distinct().Order().Take(26).ToArray();
        void Info(BinaryWriter w, int meso, int exp, IEnumerable<int> give, bool guild)
        {
            w.Write(guild ? 4 : 2);
            w.Write((byte)1); w.Write(meso);
            w.Write((byte)2); w.Write(exp);
            if (guild) { w.Write((byte)4); w.Write(123456); w.Write((byte)5); w.Write(98765); }
            var list = give.ToArray();
            w.Write(list.Length);
            for (int i = 0; i < list.Length; i++) { w.Write(list[i]); w.Write(i % 3 == 0 ? 1 : i * 7); w.Write(1 + i % 6); w.Write((byte)0); w.Write((byte)0); w.Write((byte)0); }
        }
        return DungeonRewardPacket.Read(new PacketReaderOf(w =>
        {
            switch (name)
            {
                case "rewardround": w.Write((byte)1); w.Write(3); w.Write(5); Info(w, 1234567, 7654321, items.Take(3), false); return;
                case "rewardgame": w.Write((byte)3); w.Write((byte)1); Info(w, 0, 123, [], false); return;
            }
            bool win = name != "rewardlost";
            w.Write((byte)0); w.Write((byte)(win ? 1 : 0)); w.Write(room); w.Write((byte)(name == "rewardrank" ? 0 : 1)); w.Write(754); w.Write(10); w.Write(20); w.Write(0);
            Info(w, win ? 1234567 : 0, win ? 7654321 : 0, items.Take(win ? 20 : 0), name == "rewardraid");
            Info(w, win ? 1000 : 0, win ? 2000 : 0, items.Skip(20).Take(win ? 6 : 0), name == "rewardraid");
        }).Reader);
    }

    /// <summary>A packet's body as the server writes it.</summary>
    sealed class PacketReaderOf
    {
        public readonly ByteReader Reader;
        public PacketReaderOf(Action<BinaryWriter> body)
        {
            var bytes = new MemoryStream();
            using (var w = new BinaryWriter(bytes)) body(w);
            Reader = new(bytes.ToArray());
        }
    }
}
