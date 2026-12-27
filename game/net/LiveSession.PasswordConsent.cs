using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.Launch;

namespace Ms2Godot.Net;

/// <summary>
/// The question before a password goes out in a game packet to a server that took it over https before, or to another https host (<see cref="PasswordConsent"/>):
/// for the login's two connections and for a new account.
/// </summary>
public partial class LiveSession
{
    /// <summary>This login's word of the player; null for a login that goes on with the kept id and password.</summary>
    PasswordConsent consent;

    /// <summary>The last login ended because the player did not want the password sent.</summary>
    public bool LastPasswordHeld { get; private set; }

    void PasswordStays()
    {
        LastPasswordHeld = true;
        GD.Print("live: the server no longer offers the web login as before and the player keeps the password; nothing was sent");
    }

    /// <summary>The servers that took passwords over https are kept in the server list's file. It is read only at a login or a new account.</summary>
    static void WebLoginOnFile()
    {
        if (WebLoginMemory.Kept != null) return;
        string path = ProjectSettings.GlobalizePath("user://" + ServerList.DefaultFileName);
        WebLoginMemory.Kept = (host, port) => ServerList.Load(path).WebLoginOf(host, port);
        WebLoginMemory.Keep = (host, port, web) =>
        {
            var list = ServerList.Load(path);
            if (list.Lost) return;      // a file that did not read is the server page's to tell and to write again
            if (list.LearnWebLogin(host, port, web) && !list.Save(path, out string problem)) GD.PushWarning("live: the server list is not written: " + problem);
        };
    }

    /// <summary>The question that is open. A session that ends takes the box away unanswered: that is a no.</summary>
    TaskCompletionSource<bool> plainAsk;

    PasswordConsent AskPlainPassword() => new(movedTo =>
    {
        plainAsk?.TrySetResult(false);
        var said = plainAsk = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Ui.MessageBoxLayer.Ensure(this);
        ShowPasswordQuestion(movedTo, yes => said.TrySetResult(yes));
        return said.Task;
    });

    /// <summary>The box, in the language of the game; its first button and every way to close it are "no".</summary>
    internal static void ShowPasswordQuestion(string movedTo, Action<bool> said)
    {
        var box = MessageBoxQueue.CreateWithCallback(PasswordQuestion(movedTo), 1, (button, _) => { said(button == 1); return true; });
        box.SetButtonLabels(LaunchText.Of(RegisterText.PlainNo, Ui.UiAssets.OwnText), LaunchText.Of(RegisterText.PlainYes, Ui.UiAssets.OwnText), "");
        box.SafeFirst = true;
        MessageBoxQueue.Show(box);
    }

    internal static string PasswordQuestion(string movedTo) => RegisterText.Question(movedTo, Settings.StreamerMode, Ui.UiAssets.OwnText);
}
