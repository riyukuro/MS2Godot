using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The reward notify lines of a TaskEvent packet (CSceneStateGame::FUN_141736240 @0x141736240, scenestategame.cpp:9280).</summary>
public class TaskEventNoticesTests
{
    sealed class Toasts : IAchieveToasts
    {
        public readonly List<string> Lines = new();
        public void ShowAchieve(string name, string icon, int achieveType) { }
        public void ShowItemReward(int itemId, int grade) => Lines.Add($"item {itemId} x{grade}");
        public void ShowStatPoint(int points) { }
        public void ShowSkillPoint(int points, int kind) { }
        public void ShowIconNotice(string icon, string msg, int effect) => Lines.Add($"icon {icon} | {msg} | {effect}");
    }

    static string Common(string key) => key switch
    {
        "s_goldus_promotion_reward" => "Goldus gave {0}",
        "s_snowman_winter_promotion_reward" => "Snowman gave {0}",
        _ => null,
    };
    static string Name(int id) => "item" + id;

    static TaskEventMessage Msg(byte type, bool notice, params (int, int)[] items) =>
        new(type, 0, 0, items.Length, notice, items.Select(i => new TaskEventItem(i.Item1, i.Item2)).ToArray());

    [Test] public void Type0ListsTheItemsAsRewards()
    {
        var t = new Toasts(); var notices = new List<string>();
        TaskEventNotices.Show(Msg(0, true, (11, 2), (12, 1)), null, t, Common, Name, notices.Add);
        Assert.That(t.Lines, Is.EqualTo(new[] { "item 11 x2", "item 12 x1", "icon  |  | 1" }), "no promotion key: the notice flag adds an empty line");
        Assert.That(notices, Is.EqualTo(new[] { "" }));
    }

    [Test] public void APromotionTypeFormatsItsKeyWithTheItemName()
    {
        var t = new Toasts(); var notices = new List<string>();
        TaskEventNotices.Show(Msg(TaskEventMessage.Goldus, false, (11, 2)), null, t, Common, Name, notices.Add);
        Assert.That(t.Lines, Is.EqualTo(new[] { $"icon {TaskEventNotices.GoldusImage} | Goldus gave item11 | 1" }));
        Assert.That(notices, Is.Empty);
    }

    [Test] public void TheNoticeFlagAddsTheBareKeyAndASystemNotice()
    {
        var t = new Toasts(); var notices = new List<string>();
        TaskEventNotices.Show(Msg(TaskEventMessage.Goldus, true), null, t, Common, Name, notices.Add);
        Assert.That(t.Lines, Is.EqualTo(new[] { $"icon {TaskEventNotices.GoldusImage} | Goldus gave {{0}} | 1" }));
        Assert.That(notices, Is.EqualTo(new[] { "Goldus gave {0}" }));
    }

    [Test] public void TheSnowmanTypeUsesTheRunningEventsTitle()
    {
        var t = new Toasts();
        TaskEventNotices.Show(Msg(TaskEventMessage.Snowman, false, (5, 1)), "winter", t, Common, Name, null);
        Assert.That(t.Lines, Is.EqualTo(new[] { "icon ./Data/Resource/Image/ETC/snow_winter.png | Snowman gave item5 | 1" }));
    }

    [Test] public void TheSnowmanTypeWithoutItsEventHasNoImageOrKey()
    {
        Assert.That(TaskEventNotices.Promotion(TaskEventMessage.Snowman, null), Is.Null);
        var t = new Toasts();
        TaskEventNotices.Show(Msg(TaskEventMessage.Snowman, false, (5, 1)), null, t, Common, Name, null);
        Assert.That(t.Lines, Is.EqualTo(new[] { "icon  |  | 1" }));
    }

    [Test] public void NoRewardNotifyIsNothing()
    {
        Assert.DoesNotThrow(() => TaskEventNotices.Show(Msg(TaskEventMessage.Goldus, true, (1, 1)), null, null, Common, Name, _ => Assert.Fail()));
    }
}
