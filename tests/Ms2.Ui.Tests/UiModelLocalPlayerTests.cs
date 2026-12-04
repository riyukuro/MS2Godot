using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// A dialog model made over the HUD's local player (HudScene.NewModel(hudModel)): the client has one local player behind
/// WorldService::GetLocalPlayer, asked at each use (worldmapmanager.cpp:1137 BuildNpcRewardPreview), and one status event
/// dispatcher (UIStatusEventDispatcher::NotifyStatusChanged, uistatuseventlistener.cpp:257) every listener hears. No data.
/// </summary>
public class UiModelLocalPlayerTests
{
    [Test]
    public void TheLocalPlayerAnswerIsReadAtEachUse()
    {
        var hud = new UiModel(null);
        var dialog = new UiModel(null, hud);
        Assert.That(dialog.HasLocalPlayer, Is.False, "made before the local player exists");
        hud.HasLocalPlayer = true;                          // the MyPC is set later
        Assert.That(dialog.HasLocalPlayer, Is.True, "the HUD's answer now, not the one at construction");
        hud.HasLocalPlayer = false;                         // the field is left (no local player)
        Assert.That(dialog.HasLocalPlayer, Is.False);
        dialog.HasLocalPlayer = true;                       // one answer: a set on either model is the same local player
        Assert.That(hud.HasLocalPlayer, Is.True);
        Assert.That(dialog.Player, Is.SameAs(hud.Player));
        var own = new UiModel(null);
        own.HasLocalPlayer = true;
        Assert.That((own.HasLocalPlayer, hud.HasLocalPlayer, new UiModel(null).HasLocalPlayer), Is.EqualTo((true, true, false)), "a model of its own keeps its own answer");
    }

    [Test]
    public void ADialogOverTheHudHearsTheHudsStatusEventsUntilItsListenerGoes()
    {
        var hud = new UiModel(null);
        var dialog = new UiModel(null, hud);
        var heard = new List<StatusEvent>();
        Action<StatusEvent> listener = heard.Add;
        dialog.Changed += listener;                         // UiHost.Load
        hud.Notify(StatusEvent.Riding);                     // MyPC::vfunc_120 on the HUD's model
        dialog.Notify(StatusEvent.Level);                   // the dialog's own event still reaches it, once
        Assert.That(heard, Is.EqualTo(new[] { StatusEvent.Riding, StatusEvent.Level }));
        dialog.Changed -= listener;                         // UiHost.Unload: gone from both, so the HUD holds no closed dialog
        hud.Notify(StatusEvent.Riding);
        dialog.Notify(StatusEvent.Level);
        Assert.That(heard, Has.Count.EqualTo(2));
        var hudHeard = 0;
        hud.Changed += _ => hudHeard++;
        dialog.Notify(StatusEvent.Level);
        Assert.That(hudHeard, Is.Zero, "a dialog's own event is not sent to the HUD's listeners");
    }
}
