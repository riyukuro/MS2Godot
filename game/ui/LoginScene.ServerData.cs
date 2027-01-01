using Godot;
using Ms2.Ui.Launch;
using Ms2Godot.Net;

namespace Ms2Godot.Ui;

/// <summary>The question about the server's own data as the login screen opens, before anything is typed: a game that starts again for it
/// asks for the password once (docs/server-data.md, "The question").</summary>
public partial class LoginScene
{
    bool dataAsked;

    void AskForData()
    {
        if (Scene.Passport) return;         // the ticket logs in by itself, and that login asks
        RegisterOffers.Changed += AskDataOnce;
        AskDataOnce();
    }

    void EndData() => RegisterOffers.Changed -= AskDataOnce;

    async void AskDataOnce()
    {
        if (dataAsked || !LiveSession.DataKnown) return;
        dataAsked = true;
        try { await LiveSession.AskDataEarlyAsync(this, () => !Controller.Connecting && !ServerListOpen && accountPage == null); }
        catch (Exception e) { GD.PushWarning("login: no question about the server's data: " + e.GetType().Name); }
    }
}
