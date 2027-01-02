using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>UIWebBrowserBase 0x4e6a Navigate(url, true) for this client (FindWebBrowser(0x4e6a), FUN_1418fe220): the window
/// UIWebBrowser opens when a page backend is installed, else the address opens in the system browser (see <see cref="WebPage"/>).
/// This is the only way out to a web page. The client opens every address it is given with ShellExecute and asks nothing; ours asks
/// first on purpose (<see cref="Questions"/>), as an address can come from any server or player. Only an address that stands in the
/// client itself goes out without a question (<see cref="OpenOwnPage"/>, <see cref="OpenRelease"/>).</summary>
public static class WebBrowser
{
    /// <summary>TSingleton&lt;CWebBrowserService&gt;: the maview and web api addresses the server entry sets, and the prefixes they
    /// expand. One for the process, as in the client.</summary>
    public static WebBrowserService Service { get; } = new() { Region = () => GameOptions.RegionIndex, Log = EngineCalls.Print,
        Ask = (url, go, refused) => Questions.May(url, OwnPress.Reason, go, refused) };

    /// <summary>"May this address open, for this reason?" for everything in the client that opens an address.</summary>
    public static WebQuestions Questions { get; } = NewQuestions();

    /// <summary>The server list shows the question itself when it stands there without the client's art, which a message box needs.
    /// Null everywhere else.</summary>
    internal static System.Func<WebAsk, bool> AskOnPage;

    static MessageBoxData question;

    /// <summary>The question as a message box. False when it cannot come up: then nothing opens, and it is no answer of the player's.</summary>
    static bool AskInBox(WebAsk ask)
    {
        if (Engine.GetMainLoop() is not SceneTree tree || MessageBoxLayer.Ensure(tree.Root) == null) return false;
        var box = WebQuestionBox.Make(ask, Settings.TextSize);
        MessageBoxQueue.Show(box);
        if (MessageBoxQueue.Current() != box)
        {
            box.Ended = null;
            MessageBoxQueue.Withdraw(box);
            return false;
        }
        question = box;
        return true;
    }

    /// <summary>The question that stands or waits goes away with a no: the page it belongs to is gone, or its address may not be seen.</summary>
    internal static void DropQuestion()
    {
        var box = question;
        question = null;
        MessageBoxQueue.Withdraw(box);
    }

    static WebQuestions NewQuestions()
    {
        var q = new WebQuestions
        {
            Server = () => Ms2Godot.Net.LiveSession.LoginServerKey,
            Show = ask => AskOnPage is { } page ? page(ask) : AskInBox(ask),
            Log = EngineCalls.Print,
        };
        q.Sites.Load = () => Settings.WebSites;
        q.Sites.Save = sites => Settings.SaveWebSites(sites);
        return q;
    }

    /// <summary>The in-client window (UIWebBrowser 0x4e6a) the HUD sets; it takes the addresses only while a page backend is
    /// installed (<see cref="WebBrowserService.Pages"/>).</summary>
    public static System.Action<string> InClient;

    /// <summary>UIWebBrowserBase::Navigate (@0x14135ec00): the address's prefix is expanded (ExpandUrlPrefix), then the page opens:
    /// in the client's own window when a page backend is installed, else in the system browser.</summary>
    public static void Navigate(string url) => Navigate(url, OwnPress.Reason);

    /// <summary><see cref="Navigate(string)"/> for a caller that knows who wants the address.</summary>
    public static void Navigate(string url, WebReason reason)
    {
        if (Service.Pages != null && InClient is { } inClient) AskForWindow(url, reason, inClient);
        else NavigateOutside(url, reason);
    }

    /// <summary>A page window of the client wants the address: it opens after the yes, and its browser shows that site without a
    /// second question.</summary>
    public static void AskForWindow(string url, WebReason reason, System.Action<string> window)
    {
        if (Target(Service.ExpandUrlPrefix(url)) is not { } target) return;
        Questions.May(target, reason, page => { Service.Approve(page); window(page); });
    }

    /// <summary>Whether <see cref="Navigate"/> has a page to open for the address.</summary>
    public static bool CanOpen(string url) => WebPage.Target(Service.ExpandUrlPrefix(url)) != null;

    /// <summary>UIWebBrowserBase::Navigate for a page window this client has no in-page view of (the browser popup 0x4f40):
    /// the expanded address opens in the system browser.</summary>
    public static void NavigateOutside(string url) => NavigateOutside(url, OwnPress.Reason);

    /// <summary><see cref="NavigateOutside(string)"/> for a caller that knows who wants the address.</summary>
    public static void NavigateOutside(string url, WebReason reason) => OpenExternal(Service.ExpandUrlPrefix(url), reason);

    /// <summary>UIObject::vfunc_45 "externalWeb" (uiobject.cpp:128) -> FUN_1418fe1c0 (uicommon.cpp:705): the external browser
    /// opens the address as given (no prefix is expanded there; callers that want one expand first). Only http and https
    /// addresses go out (<see cref="WebPage.Target"/>).</summary>
    public static void OpenExternal(string url) => OpenExternal(url, OwnPress.Reason);

    /// <summary><see cref="OpenExternal(string)"/> for a caller that knows who wants the address.</summary>
    public static void OpenExternal(string url, WebReason reason)
    {
        if (Target(url) is { } target) Questions.May(target, reason, Browse);
    }

    /// <summary>A page whose address stands in the client opens without a question.</summary>
    public static void OpenOwnPage(OwnPage page) => Browse(page.Url);

    /// <summary>The page of a release of this client opens without a question; any other address does nothing.</summary>
    public static void OpenRelease(string url)
    {
        string repository = UpdateCheckHost.ResolveRepository();
        if (string.IsNullOrWhiteSpace(repository) || !Ms2.Formats.Options.UpdateCheck.IsSafeReleaseUrl(url, repository)) return;
        if (Target(url) is { } target) Browse(target);
    }

    // the address is the server's text: it does not go into the log
    static string Target(string url)
    {
        string target = WebPage.Target(url);
        if (target == null) GD.Print("web: nothing to open");
        return target;
    }

    static void Browse(string target)
    {
        GD.Print("web: open " + WebAddress.Read(target)?.Site);
        Open(target);
    }

    /// <summary>The system file manager opens the folder <paramref name="path"/> (made first when missing); with
    /// MS2_SHELL_OPEN_LOG set the path is appended to that file instead.</summary>
    public static void OpenFolder(string path)
    {
        if (string.IsNullOrEmpty(path)) return;
        try { System.IO.Directory.CreateDirectory(path); }
        catch (System.Exception ex) { GD.PushWarning("open folder: " + ex.Message); return; }
        GD.Print("folder: open " + System.IO.Path.GetFileName(path.TrimEnd('/', '\\')));
        Open(path);
    }

    /// <summary>With the environment variable MS2_WEB_PAGES_LOG set to a file, a page backend that draws nothing and appends each
    /// browser request to that file is installed, so the in-client window opens (for a check without a page renderer).</summary>
    public static void InstallTestPages()
    {
        string log = TestHooks.Env(Hook.WEB_PAGES_LOG);
        if (string.IsNullOrEmpty(log) || Service.Pages != null) return;
        Service.Pages = new LoggedPages(log);
    }

    sealed class LoggedPages(string file) : IWebPages
    {
        void Log(string line) { System.IO.File.AppendAllText(file, line + "\n"); GD.Print("web page: " + line); }
        public void Open(int id, string page, string token, int windowType)
        {
            Log($"open {id} {page} token={(token.Length > 0 ? "yes" : "no")} type {windowType}");
            Service.OnNavigated(id, page);
        }
        public void Navigate(int id, string url) { Log($"go {id} {url}"); Service.OnNavigated(id, url); }
        public void Command(int id, int kind) => Log($"cmd {id} {kind}");
        public void SetWindowType(int id, int windowType) => Log($"type {id} {windowType}");
        public void Show(int id, bool show) => Log($"show {id} {show}");
        public void Resize(int id, int width, int height) => Log($"size {id} {width}x{height}");
        public void Close(int id) => Log($"close {id}");
    }

    /// <summary>The system browser opens <paramref name="target"/>; with the environment variable MS2_SHELL_OPEN_LOG set to a
    /// file, the address is appended to that file instead and no browser starts (for a check on a display nobody watches).</summary>
    static void Open(string target)
    {
        string log = TestHooks.Env(Hook.SHELL_OPEN_LOG);
        if (!string.IsNullOrEmpty(log)) { System.IO.File.AppendAllText(log, target + "\n"); return; }
        Ms2.Ui.RuntimeStderr.ForChild(() => OS.ShellOpen(target));
    }
}
