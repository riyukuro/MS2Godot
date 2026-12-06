using System.Xml.Linq;
using Ms2.Avm2;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The chat tab settings dialog (uitalkpanelsettingdialog, UI id 0x4e62) over the real movies, and the chat windows'
/// own files (UIMessenger vfunc_4 / vfunc_84, UIMessengerBrowser LoadWindows). No language's strings are compared.</summary>
public partial class HudTests
{
    sealed class TabFolder : ICharacterFolder
    {
        public readonly Dictionary<string, string> Files = new();
        public string Read(string file) => Files.GetValueOrDefault(file);
        public void Write(string file, string text) => Files[file] = text;
        public void Delete(string file) => Files.Remove(file);
        public IEnumerable<string> TabNames(string file) =>
            XDocument.Parse(Files[file]).Root!.Elements("Tab").Select(t => (string)t.Attribute("tabName"));
    }

    sealed class TabRig
    {
        public readonly UiModel M = Model();
        public readonly TabFolder Folder = new();
        public readonly MessengerBrowser Log;
        public readonly MessengerController Window;
        public readonly UiHost WindowHost;
        public TalkPanelSettingController Dialog;
        public UiHost DialogHost;
        public readonly List<MessageBoxData> Boxes = new();

        public TabRig()
        {
            M.FeatureEnabledByName = f => LobbyFeatures.IsEnabled(packs, f);
            M.HasLocalPlayer = true;
            Log = new MessengerBrowser { Model = M };
            Window = new MessengerController(M.Tables.DefaultMessengers[0], "messengerdialog0.xml", true, Log);
            WindowHost = LoadWithFolder(Window, M, Folder);
            Log.OpenNewTabDialog = () =>
            {
                Dialog = new TalkPanelSettingController { Browser = Log, ShowBox = Boxes.Add };
                DialogHost = Load(Dialog, M);
            };
            Log.IsNewTabDialogClosed = () => Dialog == null || Dialog.IsClosed;
        }

        public AsObject Box(string name) => (AsObject)DialogHost.Child(name, DialogHost.Child("m_settingMenu"));
        /// <summary>The close tween runs, then OnEndClose unloads the movie.</summary>
        public void EndClose() { for (int i = 0; i < 120 && !Dialog.IsClosed; i++) DialogHost.Player.Tick(); }
        public void Check(string name, bool on) => DialogHost.Set(Box(name), "selected", on);
    }

    static UiHost LoadWithFolder(UiController c, UiModel m, ICharacterFolder folder)
    {
        var (rt, p) = src.Open(c.Movie, r => { r.Budget = 20_000_000; r.FixedWallClock = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc); });
        p.StageW = 1920; p.StageH = 1080;
        var h = new UiHost(p, c, m) { Folder = folder };
        Assert.That(h.Load(), Is.True, c.Movie + " load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 30; i++) p.Tick();
        return h;
    }

    [Test]
    [GameData]
    public void TheChatWindowSavesItselfAndTheAdditiveTabOpensTheTabSettings()
    {
        var r = new TabRig();
        // vfunc_4 at OnLoadComplete (uimessenger.cpp:785): the window's file in the character folder, one Tab per tab
        Assert.That(r.Folder.Files.ContainsKey("messengerdialog0.xml"), Is.True);
        Assert.That(r.Folder.TabNames("messengerdialog0.xml"), Is.EqualTo(r.Window.Tabs.Select(t => t.Name)));
        int tabs = r.Window.Tabs.Count;
        r.Window.AddAdditiveTab();                      // vfunc_92: a new tab, saved, the dialog opens in mode 2
        Assert.That(r.Dialog, Is.Not.Null);
        Assert.That((r.Log.NewTabMode, r.Log.NewTabWindow), Is.EqualTo((2, r.Window)));
        Assert.That(r.Window.Tabs.Count, Is.EqualTo(tabs + 1));
        string made = r.Window.CurrentTab.Name;
        Assert.That(r.Folder.TabNames("messengerdialog0.xml"), Does.Contain(made));
        // OnLoadComplete: the tab's name in the field, its switches on the panel, Apply disabled
        Assert.That(r.Dialog.TabName(), Is.EqualTo(made));
        Assert.That(Rt.ToBoolean(r.DialogHost.Get(r.Box("m_world"), "selected")), Is.True);
        Assert.That(Rt.ToBoolean(r.DialogHost.Get(r.DialogHost.Child("m_apply"), "enabled")), Is.False);
        // the panel's choices go into the tab with the new name (FUN_141b236c0 / FUN_141b23ab0)
        r.Check("m_world", false);
        r.Check("m_trade", false);
        r.Check("m_entire", false);
        r.DialogHost.Set(r.Box("m_sliderFontsize"), "value", 14);
        r.DialogHost.Set(r.Box("m_tab"), "text", "T2");
        Assert.That(r.Dialog.TabName(), Is.EqualTo("T2"));
        Assert.That(r.Dialog.Apply(r.Dialog.TabName()), Is.EqualTo(1));
        var tab = r.Window.CurrentTab;
        Assert.That(tab.Name, Is.EqualTo("T2"));
        Assert.That((tab.Panel["Subject", "world"], tab.Panel["Notice", "trade"], tab.Panel["Subject", "guild"]), Is.EqualTo((0, 0, 1)));
        Assert.That((r.Log.Global, tab.Screen.FontSize, r.Log.GlobalScreen.FontSize), Is.EqualTo((false, 14, 14)));
        Assert.That(r.Boxes, Is.Empty);
        // OK applies again and closes: the new tab state clears; the window's next save has the renamed tab
        Assert.That(r.Dialog.OnCallback("onok", Array.Empty<object>()), Is.True);
        r.EndClose();
        Assert.That((r.Dialog.IsClosed, r.Log.NewTabMode, r.Log.NewTabWindow), Is.EqualTo((true, 0, (MessengerController)null)),
            string.Join(" | ", r.Boxes.Select(b => b.Msg)));
        r.Window.SaveTransform();
        Assert.That(r.Folder.TabNames("messengerdialog0.xml"), Does.Contain("T2").And.Not.Contain(made));
    }

    [Test]
    [GameData]
    public void TheTabSettingsRefuseAnEmptyOrTakenNameAndChangeNothing()
    {
        var r = new TabRig();
        r.Window.AddAdditiveTab();
        var tab = r.Window.CurrentTab;
        string made = tab.Name, other = r.Window.Tabs.First(t => t != tab).Name;
        Assert.That(r.Dialog.Apply(""), Is.EqualTo(0));
        Assert.That(r.Dialog.Apply(other), Is.EqualTo(0));      // FUN_141a25410: another tab of any window holds it
        Assert.That(r.Boxes.Select(b => b.Msg), Is.EqualTo(new[] { MessageBoxData.Common(0x85), MessageBoxData.Common(0x86) }));
        Assert.That(tab.Name, Is.EqualTo(made));
        // the ban text check (CBanTextChecker::FUN_140225f70) shows its own message
        r.Dialog.CheckName = n => n == "bad" ? "refused" : null;
        Assert.That(r.Dialog.Apply("bad"), Is.EqualTo(0));
        Assert.That(r.Boxes.Last().Msg, Is.EqualTo("refused"));
        Assert.That(tab.Name, Is.EqualTo(made));
    }

    [Test]
    [GameData]
    public void ClosingTheTabSettingsOfAnUnappliedAdditiveTabRemovesIt()
    {
        var r = new TabRig();
        int tabs = r.Window.Tabs.Count;
        r.Window.AddAdditiveTab();
        string made = r.Window.CurrentTab.Name;
        Assert.That(r.Dialog.EscapeKey(), Is.True);         // vfunc_69: mode 2, never applied
        Assert.That(r.Window.Tabs.Count, Is.EqualTo(tabs));
        Assert.That(r.Folder.TabNames("messengerdialog0.xml"), Does.Not.Contain(made));
        Assert.That(r.Log.NewTabMode, Is.EqualTo(0));
        // applied once (eventApply), the close button keeps it
        r.Window.AddAdditiveTab();
        made = r.Window.CurrentTab.Name;
        r.Dialog.OnCallback("eventapply", Array.Empty<object>());
        Assert.That(r.Dialog.OnCallbackBeforeDialog("onclosedialog", Array.Empty<object>()), Is.True);
        r.EndClose();
        Assert.That(r.Dialog.IsClosed, Is.True);
        Assert.That(r.Window.Tabs.Select(t => t.Name), Does.Contain(made));
        // mode 1 (the tab menu) never removes the tab
        r.Window.TabMenu(0);
        Assert.That(r.Log.NewTabMode, Is.EqualTo(1));
        r.Dialog.EscapeKey();
        Assert.That(r.Window.Tabs.Select(t => t.Name), Does.Contain(made));
    }

    [Test]
    [GameData]
    public void InitializeSharesTheDefaultScreenAndASharedFontSizeRewritesTheLog()
    {
        var r = new TabRig();
        r.Window.TabMenu(0);
        r.Log.Global = false;
        r.Log.GlobalScreen.FontSize = 12;
        r.Dialog.EventInitialize();                          // EventInitialize (:267)
        var defaults = new PanelSetting().Screen;
        Assert.That((r.Log.Global, r.Log.GlobalScreen.FontSize, r.Log.GlobalScreen.BackgroundAlpha), Is.EqualTo((true, defaults.FontSize, defaults.BackgroundAlpha)));
        Assert.That((int)Rt.ToNumber(r.DialogHost.Get(r.Box("m_sliderFontsize"), "value")), Is.EqualTo(defaults.FontSize));
        Assert.That(Rt.ToBoolean(r.DialogHost.Get(r.Box("m_entire"), "selected")), Is.True);
        r.Log.AddSystemLine("x", TalkKind.SystemNotice);
        Assume.That(r.Log.Logs.Last().Msg, Does.Contain($"size='{defaults.FontSize}'"));
        r.DialogHost.Set(r.Box("m_sliderFontsize"), "value", 15);
        Assert.That(r.Dialog.Apply(r.Window.CurrentTab.Name), Is.EqualTo(1));
        // shared: SetFontSize (@0x141a25130) rewrites every logged line
        Assert.That(r.Log.Logs.Last().Msg, Does.Contain("size='15'").And.Not.Contain($"size='{defaults.FontSize}'"));
        Assert.That(r.Log.GlobalScreen.FontSize, Is.EqualTo(15));
    }

    [Test]
    [GameData]
    public void AChatWindowClosedEmptyDeletesItsFileAndSavesNoMore()
    {
        var r = new TabRig();
        Assume.That(r.Folder.Files.ContainsKey("messengerdialog0.xml"), Is.True);
        r.Window.DeleteFile();                               // vfunc_84 (:755)
        Assert.That(r.Folder.Files.ContainsKey("messengerdialog0.xml"), Is.False);
        r.Window.SaveTransform();
        Assert.That(r.Folder.Files.ContainsKey("messengerdialog0.xml"), Is.False);
    }

    static string Window(params (string Name, int Additive)[] tabs) =>
        new XElement("MessengerDialog", tabs.Select(t => new XElement("Tab", new XAttribute("tabName", t.Name), new XAttribute("additive", t.Additive)))).ToString();

    [Test]
    public void SavedWindowsLoadOnlyValidWithAnAdditiveTab()
    {
        // FUN_141a27570 / LoadWindows (uimessenger.cpp:3689, :3809)
        var f = new TabFolder();
        Assert.That(MessengerBrowser.SavedWindows(f), Is.Empty);
        f.Files["messengerdialog0.xml"] = Window(("a", 0), ("b", 0));
        f.Files["messengerdialog2.xml"] = Window(("c", 1));
        f.Files["messengerdialog3.xml"] = "<broken";            // does not load: skipped
        Assert.That(MessengerBrowser.SavedWindows(f).Select(w => w.Name), Is.EqualTo(new[] { "messengerdialog0.xml", "messengerdialog2.xml" }));
        // no additive tab: the defaults load, the files stay
        f.Files["messengerdialog2.xml"] = Window(("c", 0));
        Assert.That(MessengerBrowser.SavedWindows(f), Is.Empty);
        Assert.That(f.Files.Count, Is.EqualTo(3));
        // a name in two files: all of them are deleted
        f.Files["messengerdialog2.xml"] = Window(("a", 1));
        Assert.That(MessengerBrowser.SavedWindows(f), Is.Empty);
        Assert.That(f.Files, Is.Empty);
        // a root that is not a chat window, or a window without tabs, also invalidates them all
        f.Files["messengerdialog0.xml"] = Window(("a", 1));
        f.Files["messengerdialog1.xml"] = new XElement("Other").ToString();
        Assert.That(MessengerBrowser.SavedWindows(f), Is.Empty);
        Assert.That(f.Files, Is.Empty);
        f.Files["messengerdialog0.xml"] = Window(("a", 1));
        f.Files["messengerdialog1.xml"] = Window();
        Assert.That(MessengerBrowser.SavedWindows(f), Is.Empty);
        Assert.That(f.Files, Is.Empty);
    }
}
