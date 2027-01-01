using System;
using System.Collections.Generic;
using System.Linq;
using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>A couple, its missions, its hall and its guests on a server that is the check itself. The player is the groom.</summary>
sealed class WeddingStock
{
    public const long Own = 1, Partner = 2, OwnAccount = 5001, PartnerAccount = 5002;
    /// <summary>The couple: <c>--names A,B</c> for names as long and wide as a player can choose.</summary>
    public static readonly string Me = Names(0) ?? "Rosewhisper", Spouse = Names(1) ?? "Thornfield";
    static string Names(int i) => ProgressWindowCheck.Arg("--names")?.Split(',').ElementAtOrDefault(i);
    const long Hour = 3600, Day = 86400;
    /// <summary>The planner whose package the game's own table names.</summary>
    const int Planner = 11004707;

    /// <summary>The server's clock.</summary>
    public long Now = 1_798_470_000;
    public readonly HudScene.WeddingWorld World;
    /// <summary>All that was asked of the server, the missions' rewards too.</summary>
    public readonly List<object> Sent = new();
    public readonly List<BillData> Bills = new();
    public int Ended;
    public readonly HashSet<int> Bag = new();
    readonly GameTables tables;
    static readonly string[] names = { "Amber", "Brindlefoot", "Coralwindward", "Dusk", "Ember", "Frostpetals", "Gale", "Hazel", "Iris", "Juniper", "Kestrel", "Larkspur" };

    public WeddingStock(GameTables tables, byte state)
    {
        this.tables = tables;
        World = new HudScene.WeddingWorld
        {
            Now = () => Now,
            CharacterId = () => Own,
            TalkNpc = () => Planner,
            EndTalk = () => Ended++,
            Send = Sent.Add,
            SendQuest = Sent.Add,
            HasItem = Bag.Contains,
            InField = id => id == Partner,
            ShowBill = Bills.Add,
            // the global files have the windows and no rows
            Halls = tables.WeddingHalls.Count > 0 ? null : OwnHalls(),
            Table = tables.Wedding.Skills.Any() ? null : OwnTable(tables),
        };
        Couple(state);
    }

    public WeddingHallTable Halls => World.Halls ?? tables.WeddingHalls;
    public WeddingTable Table => World.Table ?? tables.Wedding;
    /// <summary>The package of the planner; a table without planners has the first.</summary>
    public int Package => Halls.PackageByPlanner(Planner) is > 0 and var p ? p : 1;

    public static readonly string[] Words = { "Dinner at the harbor tonight?", "Yes! Bring the blue lanterns." };

    /// <summary>What the couple's history tells of, by the type of the entry.</summary>
    public ushort[] Told = [2, 3, 4, 5, 6];

    /// <summary>1 promised, 2 married, 3 the groom asked for the divorce, 4 the bride did.</summary>
    public void Couple(byte state, long exp = -1, string mine = null, string other = null)
    {
        if (exp < 0) exp = (Table.ExpValue(3) + Table.ExpValue(4)) / 2;
        long since = Now - (state == 1 ? Hour : 40 * Day);
        var log = state == 1 ? [] : Enumerable.Range(0, 24).Select(i => new WeddingLogEntry(Told[i % Told.Length], i % 5 == 2 ? -50 : 120 + i * 35, Now - i * 31 * Hour)).ToArray();
        World.Manager.OnPacket(new WeddingPacket(0)
        {
            Proxy = new WeddingProxyState(1, state, since, since, new WeddingPartner(Own, OwnAccount, Me, true), new WeddingPartner(Partner, PartnerAccount, Spouse, true),
                exp, mine ?? Words[0], other ?? Words[1], "", "", log),
        });
    }

    /// <summary>The couple's booking of a hall, so many hours from now, with the guests asked so far.</summary>
    public void Book(int hall, int hours, int invited = 0) => World.Manager.OnPacket(new WeddingPacket(1)
    {
        Ticket = Ticket(9, hall, Now / Hour * Hour + hours * Hour, Me, Spouse),
        Invited = Enumerable.Range(0, invited).Select(i => new KeyValuePair<long, long>(9000 + i, 9000 + i)).ToList(),
    });

    WeddingHallTicket Ticket(long sn, int hall, long time, string groom, string bride) =>
        new(sn, Package, hall, time, true, OwnAccount, Own, groom, bride, new WeddingHallFee(100, 0, 0, 0, 100), 0);

    /// <summary>An invitation to another couple's wedding.</summary>
    public void Invites(long sn, int hall, int minutes, string groom, string bride) =>
        World.Manager.OnPacket(new WeddingPacket(0x18) { Id = sn, Ticket = Ticket(sn, hall, Now + minutes * 60, groom, bride) });
    public void Uninvites(long sn) => World.Manager.OnPacket(new WeddingPacket(0x19) { Id = sn });

    /// <summary>Weddings under way and to come.</summary>
    public void Invitations(int running, int coming)
    {
        var halls = Halls.HallsOf(Package).Select(h => h.Key).ToArray();
        for (int i = 0; i < running + coming; i++)
            Invites(100 + i, halls[i % halls.Length], i < running ? -3 - i * 4 : 4 + (i - running) * 3, names[i % names.Length], names[(i + 5) % names.Length]);
    }

    /// <summary>Friends and a guild to choose guests from.</summary>
    public void People(int friends, int members)
    {
        for (int i = 0; i < friends; i++)
            World.Buddies.Add(new BuddyInfo { Id = 300 + i, CharacterId = 1300 + i, AccountId = 2300 + i, Name = Name(i), JobGroup = 1 + i % 9, JobCode = (1 + i % 9) * 10, Level = 70 - i, Online = i % 3 != 2 });
        var guild = new GuildInfo { Id = 7, Name = "Lanternlight" };
        for (int i = 0; i < members; i++)
            guild.Members.Add(new GuildMember { Mode = 3, FirstId = 2300 + friends / 2 + i, CharId = 1300 + friends / 2 + i, Name = Name(friends / 2 + i), JobCode = (1 + i % 9) * 10, Level = 65 - i, Offline = i % 2 });
        World.Guilds.Apply(new GuildMessage(0) { GuildId = 7, Info = guild });
    }

    /// <summary>One name for each number, the later ones longer.</summary>
    public static string Name(int i) => i < names.Length ? names[i] : names[i % names.Length] + names[(i / names.Length + i) % names.Length].ToLowerInvariant();

    /// <summary>The couple's missions in a row: the first one's reward taken, the next two waiting, the rest begun.</summary>
    public static QuestShotState Missions(QuestTable quests, IEnumerable<int> ids)
    {
        var state = new QuestShotState(quests, 70, []);
        state.Rewards(ids, 2);
        return state;
    }

    static WeddingHallTable OwnHalls()
    {
        static WeddingHallTable.Hall H(int field, int night, int grade, int merat) => new(field, night, merat)
        {
            Grade = grade, VideoPath = "", Desc = "", Illust = "",
            Rewards = [new(20000028, 1, 5 * grade), new(20000029, 1, grade)],
        };
        return WeddingHallTable.Of((1, 1, H(2000062, 2000001, 1, 1000)), (1, 2, H(2000023, 2000076, 2, 2000)), (1, 3, H(2000100, 2000062, 3, 3000)));
    }

    static WeddingTable OwnTable(GameTables tables)
    {
        // effects that any version's files have, so that the rows have names and pictures
        var effects = Enumerable.Range(90000001, 4000).Where(id => tables.Additional.GetLevel((uint)id, 1) is { Icon.Length: > 0 }
            && !string.IsNullOrEmpty(tables.AdditionalDescription((uint)id, 1, "name"))).Take(3).ToArray();
        var skills = effects.Select((e, i) => new WeddingTable.Skill(i + 1, 0, 1 + i * 2, e, 0.05f, 0.01f, 4, 0, 0, 0)).ToList();
        skills.Add(new WeddingTable.Skill(4, 1, 2, 0, 0, 0, 0, 20000028, 1, 1));
        skills.Add(new WeddingTable.Skill(5, 1, 8, 0, 0, 0, 0, 20000029, 1, 1));
        return WeddingTable.Of(Enumerable.Range(1, 10).Select(g => (g, (g - 1) * 1000L)), [(WeddingTable.MarriedLife, new WeddingTable.Reward(10, 1))], skills);
    }
}
