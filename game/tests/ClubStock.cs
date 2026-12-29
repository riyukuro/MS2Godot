using System;
using System.Collections.Generic;
using System.Linq;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Tests;

/// <summary>The clubs of a server that is the check itself: the player leads the first, is a member of the second and alone in the third.</summary>
sealed class ClubStock
{
    public const long Lead = 11, Member = 12, Alone = 13;
    public const string Me = "Rosewhisper";
    /// <summary>The server's clock.</summary>
    public long Now = 1_798_470_000;
    public readonly ClubBook Book = new();
    public readonly List<object> Sent = new();
    readonly int[] maps;
    static readonly string[] names = { "Amber", "Brindlefoot", "Coralwindward", "Dusk", "Ember", "Frostpetals", "Gale", "Hazel", "Iris", "Juniper" };

    /// <param name="full">The first club has as many members as one can have.</param>
    public ClubStock(GameTables tables, bool full = false)
    {
        maps = new[] { 2000062, 2000001, 2000023, 2000076, 2000100 }.Where(m => !string.IsNullOrEmpty(tables.MapName(m))).DefaultIfEmpty(2000001).ToArray();
        Book.Common = id => tables.Common(id) ?? "";
        Book.LocalName = () => Me;
        Book.Send = Sent.Add;
        var buff = tables.ClubBuffs.First;
        Book.AddClub(Club(Lead, "Morning Tea", 0, full ? ClubInfo.MaxMembers - 1 : 5, buff?.EffectId ?? 0, buff?.EffectLevel ?? 0));
        Book.AddClub(Club(Member, "Lanternlight", 1, 8, 0, 0));
        Book.AddClub(Club(Alone, "Solo", 0, 0, 0, 0));
    }

    /// <summary>A club of the player and so many others, led by the first or by the player.</summary>
    ClubInfo Club(long id, string name, int leader, int others, int buff, int level)
    {
        var c = new ClubInfo { Id = id, Name = name, State = 2, BuffId = buff, BuffLevel = level, NameChangeAvailableTime = id == Alone ? Now + 86400 : 0 };
        c.AddMember(Person(1, Me, 0));
        for (int i = 0; i < others; i++) c.AddMember(Person((int)id * 100 + i, names[i], i));
        c.Leader = c.FindMember(leader == 0 ? Me : names[0]);
        c.SetLeaderInfo(c.Leader.Info.AccountId, c.Leader.Info.CharacterId, c.Leader.Info.Name);
        return c;
    }

    static readonly long[] away = { 40, 600, 9000, 400_000 };
    ClubMember Person(int id, string name, int i) => new()
    {
        Type = 2, Offline = (byte)(i % 3 == 2 ? 1 : 0), LastOnlineTime = Now - away[i / 3 % away.Length],
        Info = new ClubMemberProxy { AccountId = 5000 + id, CharacterId = id, Name = name, Level = (short)(70 - i * 6), JobCode = 10 + i % 9 * 10, Job = (10 + i % 9 * 10) * 10 + 1, Channel = 1 + i, MapId = maps[i % maps.Length], Picture = "p" },
    };

    /// <summary>What the window asks beside the clubs themselves.</summary>
    public void Listen(ClubDialogController c)
    {
        c.Now = () => Now;
        c.MyName = () => Me;
        Book.Refresh += c.RefreshData;
        Book.Applied += c.OnApplied;
    }

    public void Leaves(long club, string name) => Book.Apply(new ClubPacket { Mode = 18, ClubId = club, Name = name });
    public void Joins(long club, string name) => Book.Apply(new ClubPacket { Mode = 17, ClubId = club, Name = Me, Member = Person(990, name, 1) });
    public void Out(long club, string name) => Book.Apply(new ClubPacket { Mode = 20, ClubId = club, Name = name, Time = Now });
    public void Leads(long club, string old, string name) => Book.Apply(new ClubPacket { Mode = 21, ClubId = club, Name = old, OtherName = name });
    public void Buffs(long club, int id, int level) => Book.Apply(new ClubPacket { Mode = 22, ClubId = club, BuffId = id, BuffLevel = level });
    public void Renames(long club, string name) => Book.Apply(new ClubPacket { Mode = 26, ClubId = club, Name = name, Time = Now + 86400 });
    public void Gone(long club) => Book.Apply(new ClubPacket { Mode = 10, ClubId = club });
}
