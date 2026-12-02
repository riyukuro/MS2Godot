using System;
using System.Collections.Generic;
using Ms2.Ui;
using Ms2.Ui.Guide;
using Ms2.Ui.Hud;
using NUnit.Framework;

/// <summary>
/// The shared hooks the tests set (<see cref="MessageBoxData.CommonByKey"/>, the sound request, the tooltip movies, the guide
/// manager and so on) are back at what they were before the first test once the last fixture of the assembly is done. A class
/// that sets one has to give it back in its own tear down: the next class that runs after it, in any order, starts clean.
/// The check runs when no fixture is left, so a fixture running next to another one cannot trip it.
/// A leak shows in the run output as "TearDown failed for test fixture KnownHooksGuard" with the hooks named; the runner does
/// not count that in the Failed total, so read the output for that line.
/// In the global namespace so it covers every fixture of the assembly.
/// </summary>
[SetUpFixture]
public sealed class KnownHooksGuard
{
    readonly Dictionary<string, (Func<object> Get, object Start)> hooks = new();

    [OneTimeSetUp]
    public void Remember()
    {
        void Watch(string name, Func<object> get) => hooks[name] = (get, get());
        Watch("MessageBoxData.CommonByKey", () => MessageBoxData.CommonByKey);
        Watch("MessageBoxTimer.Clock", () => MessageBoxTimer.Clock);
        Watch("MessageBoxQueue.Layer", () => MessageBoxQueue.Layer);
        Watch("UiSound.Requested", () => UiSound.Requested);
        Watch("UiSound.Player", () => UiSound.Player);
        Watch("UiHost.Tooltips", () => UiHost.Tooltips);
        Watch("UiHost.MouseCursor", () => UiHost.MouseCursor);
        Watch("GuideManager.Current", () => GuideManager.Current);
        Watch("ConfusionMove.Own", () => ConfusionMove.Own);
        Watch("GameTables.AdditionalCacheOf", () => GameTables.AdditionalCacheOf);
        Watch("ModalDialogController.ModalDialogId", () => ModalDialogController.ModalDialogId);
    }

    [OneTimeTearDown]
    public void TheHooksAreBack()
    {
        var left = new List<string>();
        foreach (var (name, (get, start)) in hooks)
            if (!Equals(get(), start)) left.Add(name);
        Assert.That(left, Is.Empty, "a test class left these shared hooks changed");
    }
}
