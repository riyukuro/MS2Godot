using System.Threading.Tasks;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Launch;
using Ms2Godot.Net;
using Ms2Godot.Ui.Launch;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>Making an account from the login screen: the button, for a server that offers it (<see cref="RegisterOffers"/>), and the window
/// over the form (<see cref="RegisterForm"/>). Both are ours and are drawn here over the movies too. A server that offers nothing costs
/// one question to it and one comparison a frame.</summary>
public partial class LoginScene
{
    bool registers, registerBroken;
    Task<NativeWindowArt> registerArt;
    RegisterEntry entry;
    RegisterForm account;
    RegisterPage accountPage;
    CanvasLayer accountLayer;
    /// <summary>The id an account was made with, for the form; and which line of the form had the keys.</summary>
    string madeId;
    bool keysInForm, keysInPassword;

    /// <summary>The window for a new account while it is open.</summary>
    internal RegisterPage AccountPage => accountPage;
    internal RegisterEntry AccountEntry => entry;
    /// <summary>The request, for the checks; null is the session's.</summary>
    internal static Func<string, string, CancellationToken, Task<RegisterAnswer>> TestRegister;

    static void AskPictures(NativePictures p) { RegisterButtonCanvas.Ask(p); RegisterCanvas.Ask(p); }

    void AskForRegister()
    {
        if (Scene.Passport) return;         // the ticket is the account, and there is no form
        RegisterOffers.Changed += RegisterOfferChanged;
        LiveSession.AskRegister();
        RegisterOfferChanged();
    }

    void EndRegister()
    {
        RegisterOffers.Changed -= RegisterOfferChanged;
        account?.Close();
        account = null;
        if (registerArt is { IsCompletedSuccessfully: true } made) made.Result.EndReads();
    }

    void RegisterOfferChanged()
    {
        registers = LiveSession.RegisterOffered;
        if (registers) StartRegisterArt();
    }

    bool RegisterOnPhone => PhoneUi.Chosen(GetWindow());

    void StartRegisterArt()
    {
        if (RegisterOnPhone) PhoneUi.Start(assets, GetWindow(), RegisterPhoneWindow.LayoutWidth);
        else registerArt ??= NativeWindowArt.StartPage(assets, RegisterCanvas.Movie, AskPictures);
    }

    /// <summary>The form is there to be used and nothing goes on.</summary>
    bool RegisterWanted => registers && !ServerDataLayer.IsOpen && !RestartBoxLayer.IsOpen && !registerBroken && !Controller.Connecting && !ServerListOpen && dialog != null && MovieDialog.IsViewShown(dialog);

    /// <summary>Something over the screen has the mouse and the keys: the options, a message box.</summary>
    bool RegisterCovered => options is { IsOpen: true } || MessageBoxQueue.Current() != null;

    /// <summary>Each frame: the button is there for as long as it can be used.</summary>
    void FollowRegister()
    {
        bool wanted = RegisterWanted && accountPage == null;
        if (wanted && entry == null && (registerArt is { IsCompleted: true } || RegisterOnPhone)) MakeEntry();
        if (entry != null && entry.Visible != wanted) entry.Visible = wanted;
        if (accountPage == null) return;
        // a Control gets every press before the movies do, whatever layer they are on
        var takes = RegisterCovered ? MouseBehaviorRecursiveEnum.Disabled : MouseBehaviorRecursiveEnum.Inherited;
        if (accountPage.MouseBehaviorRecursive != takes) accountPage.MouseBehaviorRecursive = takes;
    }

    string RegisterWord(string key) => LaunchText.Of(key, assets.Str);

    void MakeEntry()
    {
        string text = RegisterWord(RegisterText.Title);
        if (LookOf(RegisterPhoneWindow.LayoutWidth) is not { } look) return;
        AddChild(entry = new RegisterEntry(text, assets, look.Art, look.Phone, OpenRegister, () => !RegisterCovered, RegisterMissing));
    }

    (NativeWindowArt Art, PhoneSet Phone)? LookOf(int width)
    {
        try
        {
            if (RegisterOnPhone && PhoneUi.For(assets, GetWindow(), width) is { } set) return (null, set);
            var art = NativeWindowArt.Finish(registerArt, assets, RegisterCanvas.Movie, AskPictures);
            registerArt = Task.FromResult(art);
            if (art.Pictures.Broken is { } what) throw new System.IO.FileNotFoundException(what);
            return (art, null);
        }
        catch (Exception e) { RegisterMissing(e.Message); return null; }
    }

    /// <summary>The player's UI packs lack a part: then there is no button, and nothing else changes.</summary>
    void RegisterMissing(string what)
    {
        if (registerBroken) return;
        registerBroken = true;
        GD.PushWarning("login: no window for a new account, the UI packs lack a part of it (" + what + ")");
        Callable.From(() => { if (IsInsideTree()) CloseRegister(); }).CallDeferred();
    }

    void DropEntry()
    {
        if (entry == null) return;
        entry.QueueFree();
        entry = null;
    }

    // ---- the window

    void OpenRegister()
    {
        if (accountPage != null || !RegisterWanted) return;
        madeId = null;
        account = new RegisterForm
        {
            Text = RegisterWord, Made = id => madeId = id,
            Send = (id, password, stop) => TestRegister != null ? TestRegister(id, password, stop)
                : LiveSession.Instance?.RegisterAsync(id, password, stop) ?? Task.FromResult(new RegisterAnswer(RegisterStatus.Failed)),
        };
        account.Type(RegisterField.Id, Controller.Id);      // the password stays where it was typed
        LeaveForm();
        accountLayer = new CanvasLayer { Name = "RegisterLayer", Layer = UiCanvasOrder.Dialogs };
        AddChild(accountLayer);
        ShowRegister();
    }

    /// <summary>The window in the look for the screen as it is now, with what was typed.</summary>
    void ShowRegister()
    {
        if (accountPage != null) { accountLayer.RemoveChild(accountPage); accountPage.QueueFree(); accountPage = null; }
        if (LookOf(RegisterPhoneWindow.LayoutWidth) is not { } look) { CloseRegister(); return; }
        accountPage = look.Phone != null ? new RegisterPhonePage(account, assets, look.Phone, CloseRegister, RegisterMissing) : new RegisterDesktopPage(account, assets, look.Art, CloseRegister, RegisterMissing);
        accountLayer.AddChild(accountPage);
        FollowRegister();
    }

    void CloseRegister()
    {
        if (accountLayer == null) return;
        string made = account.Done ? madeId : null;
        account.Close();
        accountLayer.QueueFree();
        (account, accountPage, accountLayer) = (null, null, null);
        if (made != null)
        {
            // a stream has not seen the id in the window, and is not to see it now
            Controller.TakeMade(made, Settings.StreamerMode);
            keysInForm = keysInPassword = true;
        }
        BackToForm();
        FollowRegister();
    }

    /// <summary>No key goes into the form under the window.</summary>
    void LeaveForm()
    {
        keysInForm = keysInPassword = false;
        if (Controller.Native is { } form) { keysInPassword = Controller.InPassword; keysInForm = keysInPassword || form.Id is { Focused: true }; }
        else if (As3View.FocusedInputField(out var view) != null) { (keysInForm, keysInPassword) = (true, Controller.InPassword); view.Player.SetFocus(null, "mouse"); }
        Controller.Native?.Leave();
    }

    /// <summary>The keys are where they were; after an account was made in the password. On a phone a line takes them, and brings the keyboard, on a tap only.</summary>
    void BackToForm()
    {
        if (!keysInForm || TouchDisplay.Device || RegisterOnPhone || !DialogOpen) return;
        if (Controller.Native is { } form) form.TakeLine(keysInPassword);
        else if (Controller.Host?.Entity != null && Controller.Host.Child(keysInPassword ? "m_inputPW" : "m_inputID") is { } input
            && Controller.Host.Get(input, "textField") is AsTextField field) Controller.Host.Player.SetFocus(field, "mouse");
    }

    /// <summary>The screen, the look or the size of the interface is another one.</summary>
    void RelayoutRegister()
    {
        if (registers) StartRegisterArt();
        bool phone = RegisterOnPhone;
        var screen = phone ? PhoneUi.ScreenOf(GetWindow()) : default;
        if (entry != null)
        {
            if (phone ? entry.Phone?.M.Screen.Layout == screen.Layout : entry.Button != null) entry.Fit();
            else DropEntry();
        }
        if (accountPage == null) return;
        if (accountPage is RegisterPhonePage page ? phone && page.Window.M.Screen.Layout == screen.Layout : !phone) accountPage.Relayout();
        else ShowRegister();
    }

    /// <summary>A device's back button: one step in the window for a new account; false when that is not open.</summary>
    internal bool GoBack()
    {
        if (accountPage == null || !IsInsideTree() || RegisterCovered) return false;
        accountPage.GoBack();
        return true;
    }
}
