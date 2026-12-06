using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The tree watering event: the context CGameRule keeps (gameeventcontext.cpp:1660-1735), TreeWateringAction (action key 0x1c,
/// actionkeyobject.cpp:3118-3212) and StateTreeWatering (unit_140ad5280_statetreewateringcontext.cpp).
/// </summary>
public class TreeWateringTests
{
    static TreeWateringEvent Ctx(int id = 7, int dailyLimit = 3, int bonusLimit = 2, long dayBegin = 1000, long dayEnd = 2000) =>
        new(id, 1500, [], [(dayBegin, dayEnd)], dailyLimit, 0, 0, 0, bonusLimit, 0, 0, 0, [], 0, "Tree01", 20000123,
            "Water_A", "Emotion_B", "");

    static GameEventMessage Msg(byte kind, params TreeWateringEvent[] events) =>
        new(kind, [], [], false) { TreeWateringEvents = events };

    static GameEventMessage Removed(params int[] ids) => new(2, [], ids, false);

    [Test]
    public void TheRuleAddsRemovesAndRestartsAsTheReactorEvents()
    {
        var rule = new TreeWateringRule();
        var a = Ctx(7);
        rule.Apply(Msg(0, a));
        Assert.That(rule.Current, Is.SameAs(a));
        rule.Apply(Msg(1, Ctx(7, dailyLimit: 9)));
        Assert.That(rule.Current, Is.SameAs(a), "kinds 0 and 1 skip an id already held");
        rule.Apply(Removed(8));
        Assert.That(rule.Current, Is.SameAs(a), "removing an id not held changes nothing");
        rule.Apply(Removed(7));
        Assert.That(rule.Current, Is.Null);
        var b = Ctx(7, dailyLimit: 9);
        rule.Apply(Msg(0, a));
        rule.Apply(Msg(3, b));
        Assert.That(rule.Current, Is.SameAs(b), "kind 3 stops the held event and starts the new one");
        rule.Clear();
        Assert.That(rule.Current, Is.Null);
        rule.Apply(Msg(1, a));
        Assert.That(rule.Current, Is.SameAs(a), "after the clear the id is new again");
    }

    static TreeWateringFacts Near(int watered = 0, int bonused = 0, bool item = true, long now = 500, int state = 0, float d = 100) =>
        new() { Usable = true, State = state, TreeFound = true, PlanarDistance = d, Watered = watered, Bonused = bonused, HasWaterItem = item, Now = now };

    [Test]
    public void TheActionAppliesForAWateringWithTheItemUnderTheDailyLimit()
    {
        var c = Ctx();
        Assert.That(TreeWateringAction.Applies(c, Near()), Is.True);
        Assert.That(TreeWateringAction.Activate(c, Near(), out string anim), Is.EqualTo(TreeWateringAction.KindWater));
        Assert.That(anim, Is.EqualTo("Water_A"));
        Assert.That(TreeWateringAction.CaptionId(c, Near()), Is.EqualTo(0xd19));
        Assert.That(TreeWateringAction.Applies(c, Near(item: false)), Is.False, "no water item, no emotion day");
        Assert.That(TreeWateringAction.Applies(c, Near(watered: 3)), Is.False, "the daily limit reached outside an emotion day");
        Assert.That(TreeWateringAction.CaptionId(c, Near(watered: 3)), Is.Zero);
        Assert.That(TreeWateringAction.Applies(null, Near()), Is.False, "no context");
    }

    [Test]
    public void TheGatesAreTheStateTheTreeAndTheRange()
    {
        var c = Ctx();
        Assert.That(TreeWateringAction.Applies(c, Near(state: TreeWateringAction.StateId)), Is.False, "already in 0x3e");
        Assert.That(TreeWateringAction.Applies(c, Near(state: 0x1e)), Is.False);
        Assert.That(TreeWateringAction.Applies(c, Near(d: 399.9f)), Is.True);
        Assert.That(TreeWateringAction.Applies(c, Near(d: 400f)), Is.False, "the distance must be under 400");
        var f = Near();
        f.TreeFound = false;
        Assert.That(TreeWateringAction.Applies(c, f), Is.False, "FindEntityByName found no tree");
        f = Near();
        f.Usable = false;
        Assert.That(TreeWateringAction.Applies(c, f), Is.False, "dead, no player or the move gate shut");
    }

    [Test]
    public void OnAnEmotionDayTheBonusFollowsTheDailyLimit()
    {
        var c = Ctx();
        var f = Near(watered: 3, item: false, now: 1500);
        Assert.That(TreeWateringAction.Applies(c, f), Is.True);
        Assert.That(TreeWateringAction.Activate(c, f, out string anim), Is.EqualTo(TreeWateringAction.KindBonus));
        Assert.That(anim, Is.EqualTo("Emotion_B"));
        Assert.That(TreeWateringAction.CaptionId(c, f), Is.EqualTo(0xd1a));
        Assert.That(TreeWateringAction.Applies(c, Near(watered: 3, bonused: 2, now: 1500)), Is.False, "the bonus limit reached");
        Assert.That(TreeWateringAction.Applies(c, Near(watered: 2, item: false, now: 1500)), Is.False,
            "the bonus waits for the daily limit");
        Assert.That(TreeWateringAction.CaptionId(c, Near(watered: 2, item: false, now: 1500)), Is.EqualTo(0xd1a),
            "the caption does not test the daily limit");
        Assert.That(TreeWateringAction.Activate(c, Near(watered: 1, now: 1500), out _), Is.EqualTo(TreeWateringAction.KindWater),
            "the watering comes first");
    }

    sealed class Host : ITreeWateringHost
    {
        public readonly List<string> Log = new();
        public readonly List<byte[]> Sent = new();
        public ICastingEventListener Listener;
        public void Send(IOutPacket p)
        {
            var w = new Maple2.PacketLib.Tools.ByteWriter();
            p.Write(w);
            Assert.That(p.Op, Is.EqualTo(Outbound.TreeWatering));
            Sent.Add(w.Buffer.AsSpan(0, w.Length).ToArray());
            Log.Add("send");
        }
        public string Common(int id) => $"c{id:x}";
        public void StartCasting(ICastingEventListener l, string text, int ms) { Listener = l; Log.Add($"cast {text} {ms}"); }
        public void CancelCasting() => Log.Add("cancel");
        public void PlayAnimation(string name) => Log.Add("anim " + name);
        public void PlayIdle() => Log.Add("idle");
        public void ReleaseHeldItem() => Log.Add("release");
    }

    [Test]
    public void TheStateSendsOnlyAfterTheCastFinished()
    {
        var h = new Host();
        var s = new TreeWateringState(h);
        Assert.That(s.Running, Is.False);
        s.Begin(TreeWateringAction.KindWater, 5000, "Water_A");
        Assert.That(h.Log, Is.EqualTo(new[] { "release", "cast cd1b 5000", "anim Water_A" }));
        Assert.That(h.Listener, Is.SameAs(s));
        Assert.That(s.Update(false), Is.True, "before the finish the state holds");
        Assert.That(h.Sent, Is.Empty);
        s.OnCastingFinished();
        Assert.That(s.Update(false), Is.False);
        Assert.That(h.Sent, Is.EqualTo(new[] { new byte[] { 0 } }));
        Assert.That(s.Sent && s.Finished, Is.True);
        Assert.That(h.Log.Skip(3), Is.EqualTo(new[] { "send", "idle", "cancel" }));
        Assert.That(s.Update(false), Is.False);
        Assert.That(h.Sent, Has.Count.EqualTo(1), "once");

        h = new Host();
        s = new TreeWateringState(h);
        s.Begin(TreeWateringAction.KindBonus, 3000, "Emotion_B");
        Assert.That(h.Log[1], Is.EqualTo("cast cd1c 3000"));
        s.OnCastingFinished();
        s.Update(true);
        Assert.That(h.Sent, Is.EqualTo(new[] { new byte[] { 1 } }), "the finished cast sends even with a move input");
    }

    [Test]
    public void AMoveOrAHitLeavesWithoutASend()
    {
        var h = new Host();
        var s = new TreeWateringState(h);
        s.Begin(TreeWateringAction.KindWater, 5000, "Water_A");
        Assert.That(s.Update(true), Is.False);
        Assert.That(s.Finished && !s.Sent, Is.True);
        Assert.That(h.Log.Skip(3), Is.EqualTo(new[] { "idle", "cancel" }));
        s.OnCastingFinished();
        s.Update(false);
        Assert.That(h.Sent, Is.Empty, "a finish after leaving sends nothing");

        h = new Host();
        s = new TreeWateringState(h);
        s.Begin(TreeWateringAction.KindWater, 5000, "Water_A");
        s.Hit();
        Assert.That(s.Finished, Is.True);
        Assert.That(h.Log.Skip(3), Is.EqualTo(new[] { "idle", "cancel" }));
        Assert.That(h.Sent, Is.Empty);
    }

    [Test]
    public void TheDurationAndTheLabelFollowTheKind()
    {
        Func<string, int, int> table = (k, d) => k == "TreewateringEmotion" ? 2500 : k == "SummonRideeDuration" ? 4000 : d;
        Func<string, int, int> none = (_, d) => d;
        Assert.That(TreeWateringState.Duration(TreeWateringAction.KindWater, table), Is.EqualTo(4000));
        Assert.That(TreeWateringState.Duration(TreeWateringAction.KindBonus, table), Is.EqualTo(2500));
        Assert.That(TreeWateringState.Duration(TreeWateringAction.KindWater, none), Is.EqualTo(5000));
        Assert.That(TreeWateringState.Duration(TreeWateringAction.KindBonus, none), Is.EqualTo(3000));
        Assert.That(TreeWateringState.LabelId(TreeWateringAction.KindWater), Is.EqualTo(0xd1b));
        Assert.That(TreeWateringState.LabelId(TreeWateringAction.KindBonus), Is.EqualTo(0xd1c));
        Assert.That(TreeWateringState.LabelId(0), Is.Zero);
    }

    /// <summary>Key 0x1c is last in the map's ascending order: every other action of the normal map comes first.</summary>
    [Test]
    public void ThePickPutsTheTreeWateringLast()
    {
        Assert.That(ActionKeyPoll.Pick(false, false, false, false, false, false, false, true), Is.EqualTo(ActionKeyTarget.TreeWatering));
        Assert.That(ActionKeyPoll.Pick(false, false, false, false, false, false, true, true), Is.EqualTo(ActionKeyTarget.HoldPc));
        Assert.That(ActionKeyPoll.Pick(false, false, false, false, false, true, false, true), Is.EqualTo(ActionKeyTarget.Reactor));
        Assert.That(ActionKeyPoll.Pick(true, false, false, false, false, false, false, true), Is.EqualTo(ActionKeyTarget.Interact));
    }
}

/// <summary>The common strings the tree watering shows (0xd19-0xd21) are in both data sets' tables.</summary>
[DataFixture]
public class TreeWateringStringTests
{
    static GameTables tables { get => tablesBySet.Value; set => tablesBySet.Value = value; }
    static readonly PerDataSet<GameTables> tablesBySet = new();
    static GameTables Tables() => tables ??= new GameTables(new PackSet(DataSets.Dir()), "en");

    [Test, GameData]
    public void EveryTreeWateringTextIsInTheTable()
    {
        var t = Tables();
        for (int id = 0xd19; id <= 0xd21; id++)
        {
            string key = CommonStringIds.Key(id);
            Assert.That(key, Does.StartWith("s_treewatering_"), $"{id:x}");
            Assert.That(t.Common(key), Is.Not.Null.And.Not.Empty, key);
        }
        Assert.That(CommonStringIds.Key(0xd1d), Is.EqualTo("s_treewatering_wateringreward"));
        Assert.That(CommonStringIds.Key(0xd21), Is.EqualTo("s_treewatering_nomore_emotion_reward"));
    }
}
