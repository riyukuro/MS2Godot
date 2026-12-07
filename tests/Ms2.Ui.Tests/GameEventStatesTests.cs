using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// GameEventManagerCli's per-name count of held events (gameeventmanagercli.cpp): Add (@0x140ceb730, :211) holds an id not
/// held yet and counts its name, Remove (@0x140ceb880, :225) counts it down, Update (kind 3) replaces the held event of an
/// id; IsEnabled (@0x140cead80, :121) is a count above 0. The festival item's use reads it.
/// </summary>
public class GameEventStatesTests
{
    static GameEventMessage M(byte kind, (int, string)[] names, params int[] removed) =>
        new(kind, Array.Empty<ShutdownInteractObjectEvent>(), removed, false) { Names = names };

    [Test]
    public void ANameIsEnabledWhileOneOfItsEventsIsHeld()
    {
        var s = new GameEventStates();
        Assert.That(s.IsEnabled("Festival"), Is.False);
        s.Apply(M(0, new[] { (41, "Festival"), (42, "Festival"), (77, "FinishPayback") }));
        s.Apply(M(1, new[] { (41, "Festival") }));
        Assert.That((s.IsEnabled("Festival"), s.IsEnabled("FinishPayback"), s.IsEnabled(null)), Is.EqualTo((true, true, false)));
        s.Apply(M(2, Array.Empty<(int, string)>(), 41));
        Assert.That(s.IsEnabled("Festival"), Is.True, "an id held twice counts once: 42 still holds it");
        s.Apply(M(2, Array.Empty<(int, string)>(), 42, 99));
        Assert.That(s.IsEnabled("Festival"), Is.False, "both removed; an unknown id changes nothing");
        s.Apply(M(3, new[] { (77, "Festival") }));
        Assert.That((s.IsEnabled("Festival"), s.IsEnabled("FinishPayback")), Is.EqualTo((true, false)), "the update replaces id 77's event");
        s.Apply(M(3, new[] { (999, "GhostEvent") }));
        Assert.That(s.IsEnabled("GhostEvent"), Is.False, "an update of an id not held holds nothing");
        s.Clear();
        Assert.That(s.IsEnabled("Festival"), Is.False);
    }

    [Test]
    public void HasAnswersForAHeldIdNotAName()
    {
        // GameEventManagerCli::Find (the type 2 require of CAchieve::CheckRequire, achievecondition.cpp:266)
        var s = new GameEventStates();
        Assert.That(s.Has(41), Is.False);
        s.Apply(M(0, new[] { (41, "Festival") }));
        Assert.That((s.Has(41), s.Has(42)), Is.EqualTo((true, false)));
        s.Apply(M(2, Array.Empty<(int, string)>(), 41));
        Assert.That(s.Has(41), Is.False);
        s.Apply(M(0, new[] { (41, "Festival") }));
        s.Clear();
        Assert.That(s.Has(41), Is.False);
    }

    [Test]
    public void GameEventChangedNotifiesAddUpdateAndIgnoresRemoveForQuestAutoStart()
    {
        // CQuestManager::OnNotifyGameEventChanged (questmanager_2.cpp:756-762) + GameEventManagerCli (gameeventmanagercli.cpp:163, :184, :201)
        var s = new GameEventStates();
        var log = new List<(int Id, string Name, int Type)>();
        int questDirty = 0;
        s.Changed += (id, name, type) =>
        {
            log.Add((id, name, type));
            if (GameEventStates.MarksQuestAvailableDirty(type)) questDirty++;
        };

        // GameEventManagerCli::Packet0 (gameeventmanagercli.cpp:131-149) adds without posting NotifyGameEventChanged
        s.Apply(M(0, new[] { (10, "Initial") }));
        Assert.That(s.IsEnabled("Initial"), Is.True);
        Assert.That(log, Is.Empty, "Packet0 bulk list must not fire Changed");
        Assert.That(questDirty, Is.EqualTo(0));

        // GameEventManagerCli::Packet1 (gameeventmanagercli.cpp:152-164) posts NotifyGameEventChanged(id, name, 0) when Add succeeds
        s.Apply(M(1, new[] { (41, "Festival") }));       // add -> type 0 -> marks dirty
        s.Apply(M(1, new[] { (41, "Festival") }));       // duplicate id -> Add returns false -> no notify
        s.Apply(M(2, Array.Empty<(int, string)>(), 41)); // remove -> type 1 -> ignored by OnNotifyGameEventChanged
        s.Apply(M(2, Array.Empty<(int, string)>(), 99)); // unknown id -> no notify
        s.Apply(M(3, new[] { (77, "UpdateEv") }));       // update -> type 2 -> marks dirty

        Assert.That(log, Is.EqualTo(new[] { (41, "Festival", 0), (41, "Festival", 1), (77, "UpdateEv", 2) }));
        Assert.That(questDirty, Is.EqualTo(2));
        Assert.That(GameEventStates.MarksQuestAvailableDirty(0), Is.True);
        Assert.That(GameEventStates.MarksQuestAvailableDirty(1), Is.False);
        Assert.That(GameEventStates.MarksQuestAvailableDirty(2), Is.True);
    }

    [Test]
    public void AchieveClearedNotifiesNonType8GradeOrStateCompletion()
    {
        // CAchieveManager::NotifyClear (achievemanager.cpp:569, :588) -> NotifyClearAchieve -> CQuestManager::FUN_1416ca780 (questmanager_2.cpp:742)
        var normal = new AchieveData(21100001, 2, 1, 1, new Dictionary<int, int> { [1] = 1, [2] = 1 }) { MaxGrade = 2 };
        var hiddenType8 = new AchieveData(81100001, 8, 1, 1, new Dictionary<int, int> { [1] = 1 }) { MaxGrade = 1 };
        var book = new AchieveBook(new Dictionary<int, AchieveData> { [normal.Id] = normal, [hiddenType8.Id] = hiddenType8 });
        var cleared = new List<int>();
        book.Cleared += cleared.Add;

        book.Apply(new AchieveMessage.Reload());
        // Progress without grade/state change does not fire Cleared
        book.Apply(new AchieveMessage.Update(normal.Id, new AchieveProgress(2, 1, 1, 1, false, 5, new Dictionary<int, long> { [1] = 5 })));
        Assert.That(cleared, Is.Empty);
        // Advancing CurGrade fires Cleared
        book.Apply(new AchieveMessage.Update(normal.Id, new AchieveProgress(2, 1, 2, 1, false, 10, new Dictionary<int, long> { [1] = 10 })));
        // Completing to state 3 fires Cleared
        book.Apply(new AchieveMessage.Update(normal.Id, new AchieveProgress(3, 1, 2, 1, false, 20, new Dictionary<int, long> { [1] = 10, [2] = 20 })));
        // Type 8 trophy returns early before NotifyClearAchieve (achievemanager.cpp:569)
        book.Apply(new AchieveMessage.Update(hiddenType8.Id, new AchieveProgress(3, 1, 1, 1, false, 1, new Dictionary<int, long> { [1] = 1 })));

        Assert.That(cleared, Is.EqualTo(new[] { normal.Id, normal.Id }));
    }
}
