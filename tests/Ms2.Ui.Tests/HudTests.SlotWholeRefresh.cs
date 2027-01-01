using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Skills;
using Ms2.Avm2.Flash;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>A whole skill book or key table of the running game: a level up brings both in one frame.</summary>
public partial class HudTests
{
    sealed class CountedSlot : IQuickSlotView
    {
        public int Shows, Elements, Starts;
        public string Icon; public int Gray; public object Count;
        public AsDisplayObject Place => null;
        public double IconScale => 1;
        public void Show(List<(string Name, object Value)> members)
        {
            Shows++;
            foreach (var (name, value) in members)
                if (name == "iconPath") Icon = (string)value;
                else if (name == "grayColor") Gray = (int)value;
                else if (name == "itemCount") Count = value;
        }
        public void SetElement(uint element, string icon, bool gray) { Elements++; Icon = icon; }
        public void ClearElement(string icon, bool gray) { Elements++; Icon = icon; }
        public void StartCooldown(float remain, float total) => Starts++;
        public void EndCooldown() { }
        public void TweenIcon() { }
    }

    const int OwnSkill = 11000011, OtherSkill = 11000012, SwapBuff = 11000081;

    sealed class SlotStage
    {
        public UiHost Host; public MainPlayerInfoController Bar; public CountedSlot[] Slots;
        public int Worlds; public float Remain; public bool Swapped; public short Level = 20; public JobSystem Jobs;
        readonly ServerKeyTable keys = new();

        public SlotStage(bool views)
        {
            var m = Model();
            Keys(0, 0, (3, OwnSkill), (5, OwnSkill));
            m.Keys = new KeyTable(packs, "en"); m.ServerKeys = keys; m.Keys.Apply(keys);
            Jobs = new JobSystem(m.Tables.Skills);
            Book(1);
            var held = m.Tables.Skills.GetSkillData(OwnSkill).Weapons.First();
            Bar = new MainPlayerInfoController
            {
                Send = _ => { },
                SlotWorld = () =>
                {
                    Worlds++;
                    return world ??= new SlotWorld
                    {
                        Tables = m.Tables.Skills, HasPc = true, Jobs = Jobs, Level = 20, Hp = 1000, Sp = 1000, Ep = 1000,
                        Field = new SlotField(), Weapon = (held.RightHand, held.LeftHand),
                        HasEffect = (id, level, count, compare) => Swapped && id == SwapBuff,
                        CooldownRemain = (_, _) => Remain, CooldownTotal = _ => (3f, false),
                    };
                },
            };
            Host = Load(Bar, m);
            Bar.OnKeyTable();
            if (views)
            {
                Slots = Enumerable.Range(0, MainPlayerInfoController.SlotCount).Select(_ => new CountedSlot()).ToArray();
                Bar.SetSlotViews(Slots);
            }
            Bar.FlushSlotRefresh();
            Forget();
        }

        SlotWorld world;

        public void Book(int level) => Jobs.Read(1, 100, new[] { new BookSkill(OwnSkill, level, false, level > 0, false) });

        public void Keys(byte mode, short page, params (int Slot, int Skill)[] filled)
        {
            var one = filled.Select(f => (f.Slot, new QuickSlotEntry(f.Skill, 0, 0))).ToArray();
            keys.Apply(new Maple2.PacketLib.Tools.ByteReader(ServerKeyTable.Write(mode, false, Array.Empty<KeyBinding>(), page,
                new IReadOnlyList<(int, QuickSlotEntry)>[] { one, one })));
        }

        /// <summary>What a level up brings: the whole book, then the whole key table.</summary>
        public void LevelUp(short page, params (int Slot, int Skill)[] filled)
        {
            Bar.QueueWholeRefresh();
            Keys(7, page, filled);
            Bar.TakeKeyTable();
            Bar.QueueWholeRefresh();
        }

        public void Forget()
        {
            Worlds = 0;
            foreach (var s in Slots ?? []) s.Shows = s.Elements = s.Starts = 0;
        }

        public int[] Told => Slots.Select((s, i) => (s, i)).Where(x => x.s.Shows + x.s.Elements + x.s.Starts > 0).Select(x => x.i).ToArray();
    }

    /// <summary>The client tells no slot for the book (CSceneStateGame::OnJob, scenestategame.cpp:7449) and only those with another
    /// entry for the table (UpdateQuickSlots, uimainplayerinfo.cpp:1209). Before, each of the two told all 25, which also lit every
    /// slot without a cooldown.</summary>
    [Test, GameData]
    public void ALevelUpTellsNoSlotThatShowsTheSame()
    {
        var s = new SlotStage(true);
        s.LevelUp(0, (3, OwnSkill), (5, OwnSkill));
        Assert.That(s.Told, Is.Empty, "before the frame's refresh");
        s.Bar.FlushSlotRefresh();
        Assert.That(s.Told, Is.Empty);
        Assert.That(s.Worlds, Is.EqualTo(1), "the slots are read once");
        Assert.That(s.Bar.HasPendingSlotRefresh, Is.False);
    }

    [Test, GameData]
    public void AMoviesSlotThatShowsTheSameKeepsItsData()
    {
        var s = new SlotStage(false);
        object Data(int i) => s.Host.Get(s.Bar.SlotObject(i), "data");
        var (was, other) = (Data(3), Data(5));
        Assert.That(was, Is.Not.Null);
        s.LevelUp(0, (3, OwnSkill), (5, OtherSkill));
        s.Bar.FlushSlotRefresh();
        Assert.That(Data(3), Is.SameAs(was));
        Assert.That(Data(5), Is.Not.SameAs(other));
        Assert.That(s.Host.RT.Errors, Is.Empty);
    }

    [Test, GameData]
    public void OnlyTheSlotWithAnotherEntryIsToldAndOnce()
    {
        var s = new SlotStage(true);
        s.LevelUp(0, (3, OwnSkill), (5, OtherSkill), (6, OwnSkill));
        Assert.That(s.Bar.ShownEntry(5).SkillId, Is.EqualTo(OtherSkill), "what the slot holds follows the packet at once");
        s.Bar.FlushSlotRefresh();
        Assert.That(s.Told, Is.EqualTo(new[] { 5, 6 }));
        Assert.That((s.Slots[5].Shows, s.Slots[6].Shows), Is.EqualTo((1, 1)));
        Assert.That(s.Slots[6].Icon, Is.EqualTo(s.Slots[3].Icon));
        s.Forget();
        s.LevelUp(0, (3, OwnSkill), (5, OtherSkill));
        s.Bar.FlushSlotRefresh();
        Assert.That(s.Told, Is.EqualTo(new[] { 6 }), "a slot that lost its entry");
        Assert.That(s.Slots[6].Icon, Is.Null.Or.Empty);
    }

    /// <summary>Another page is taken with force (uimainplayerinfo.cpp:997): each slot of it that holds something is bound anew.</summary>
    [Test, GameData]
    public void AnotherPageTellsTheFilledSlotsOnce()
    {
        var s = new SlotStage(true);
        s.LevelUp(1, (3, OwnSkill), (5, OwnSkill));
        s.Bar.FlushSlotRefresh();
        Assert.That(s.Told, Is.EqualTo(new[] { 3, 5 }));
        Assert.That((s.Slots[3].Shows, s.Bar.ShortkeyPage), Is.EqualTo((1, 2)));
    }

    [Test, GameData]
    public void ASkillTheBookTakesAwayTurnsItsSlotsGray()
    {
        var s = new SlotStage(true);
        Assert.That(s.Slots[3].Gray, Is.Zero);
        s.Book(0);
        s.LevelUp(0, (3, OwnSkill), (5, OwnSkill));
        s.Bar.FlushSlotRefresh();
        Assert.That((s.Slots[3].Shows, s.Slots[3].Gray), Is.EqualTo((1, 1)));
        Assert.That(s.Told, Is.EqualTo(new[] { 3, 5 }));
    }

    /// <summary>A cooldown that runs is told again, as its clock is the slot's own; one that is over is not.</summary>
    [Test, GameData]
    public void ARunningCooldownGoesOnThroughALevelUp()
    {
        var s = new SlotStage(true);
        ulong key = s.Host.Model.Tables.Skills.GetSkillData(OwnSkill).CooldownKey;
        s.Remain = 2;
        s.Bar.OnCooldownStarted(key);
        s.Bar.FlushSlotRefresh();
        s.Forget();
        s.LevelUp(0, (3, OwnSkill), (5, OwnSkill));
        s.Bar.FlushSlotRefresh();
        Assert.That(s.Told, Is.EqualTo(new[] { 3, 5 }));
        s.Remain = 0;
        s.Bar.OnCooldownEnded(key);
        s.Bar.FlushSlotRefresh();
        s.Forget();
        s.LevelUp(0, (3, OwnSkill), (5, OwnSkill));
        s.Bar.FlushSlotRefresh();
        Assert.That(s.Told, Is.Empty);
    }

    [Test, GameData]
    public void ASkillSwappedByItsBuffShowsTheSwapAfterALevelUp()
    {
        var s = new SlotStage(true);
        string own = s.Slots[3].Icon;
        s.Swapped = true;
        s.LevelUp(0, (3, OwnSkill), (5, OwnSkill));
        s.Bar.FlushSlotRefresh();
        Assert.That(s.Slots[3].Icon, Is.Not.EqualTo(own));
        Assert.That(s.Slots[3].Elements, Is.EqualTo(1));
        s.Forget();
        s.LevelUp(0, (3, OwnSkill), (5, OwnSkill));
        s.Bar.FlushSlotRefresh();
        Assert.That(s.Told, Is.Empty, "the swap shows already");
        s.Swapped = false;
        s.Bar.QueueSlotRefresh(0xd);
        s.LevelUp(0, (3, OwnSkill), (5, OwnSkill));
        s.Bar.FlushSlotRefresh();
        Assert.That(s.Slots[3].Icon, Is.EqualTo(own));
    }

    [Test, GameData]
    public void SlotsThatShowTheSameAreReadWithoutAllocating()
    {
        var s = new SlotStage(true);
        long bytes = Alloc.Least(() =>
        {
            for (int k = 0; k < 20; k++)
            {
                s.Bar.QueueWholeRefresh();
                s.Bar.FlushSlotRefresh();
            }
        });
        Assert.That(s.Told, Is.Empty);
        Assert.That(bytes, Is.Zero);
    }

    /// <summary>A level up raises several status events, and each of them reaches every open window.</summary>
    [Test, GameData]
    public void AStatusEventReachesAWindowWithoutAllocating()
    {
        var m = Model();
        var bar = new MainPlayerInfoController { Send = _ => { } };
        Load(bar, m);
        m.Notify(StatusEvent.Guild);
        Assert.That(Alloc.Least(() => { for (int k = 0; k < 20; k++) m.Notify(StatusEvent.Guild); }), Is.Zero);
    }
}
