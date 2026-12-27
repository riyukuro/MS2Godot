using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>What the login form keeps to itself, and what waits for it.</summary>
public class LoginSecretsTests
{
    static (LoginDialogController, Player, LoginView) Open(string saved = "someone")
    {
        var c = new LoginDialogController { SavedId = saved };
        var host = new LoginWindowHost(c);
        Assert.That(new UiHost(host.Player, c, new UiModel(null)).Load(), Is.True);
        return (c, host.Player, c.Native);
    }

    /// <summary>The debug endpoint tells the texts of a movie: of a password its stars.</summary>
    [Test]
    public void TheDebugTreeShowsNoPassword()
    {
        var (c, p, _) = Open();
        c.TabKey();
        foreach (var ch in "secret") { p.Key(0, ch, true, true); p.Key(0, 0, false, true); }
        Assert.That(((AsTextField)c.Host.Child("m_inputPW")).DrawnText, Is.EqualTo("******"));
        foreach (var file in Directory.GetFiles(Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../../game/devtools"), "DevEndpoint*.cs"))
            Assert.That(System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(file), @"\b(tf|field)\.(Text|text)\b"), Is.Empty, Path.GetFileName(file));
    }

    /// <summary>In streamer mode the stored name is not shown; it is not forgotten for that.</summary>
    [Test]
    public void AHiddenNameStaysStored([Values] bool hidden)
    {
        var c = new LoginDialogController { SavedIdHidden = hidden };
        var saved = new List<bool>();
        c.SaveIdChanged += saved.Add;
        var host = new LoginWindowHost(c);
        Assert.That(new UiHost(host.Player, c, new UiModel(null)).Load(), Is.True);
        Assert.That((c.Id, c.SaveId, c.Native.SaveId, saved[^1]), Is.EqualTo(("", hidden, hidden, hidden)));
    }

    /// <summary>What could not be done while a login was on its way (the phone was turned) is done once the form is back.</summary>
    [Test]
    public void AFailedLoginIsToldOnceTheFormIsBack()
    {
        var (c, _, v) = Open();
        int told = 0;
        c.Failed += () => { told++; Assert.That((c.Connecting, v.Usable), Is.EqualTo((false, true))); };
        c.EnterKey();
        c.Popdown();
        Assert.That(told, Is.Zero);
        c.ShowConnectFailure();
        Assert.That(told, Is.EqualTo(1));
        string scene = File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../../game/ui/LoginScene.cs"));
        Assert.That(scene, Does.Contain("Controller.Failed += DrawingChanged;"));
    }
}
