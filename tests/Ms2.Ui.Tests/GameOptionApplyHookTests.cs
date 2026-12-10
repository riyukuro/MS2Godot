using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Maple2.PacketLib.Tools;
using Ms2.Avm2.Flash;
using Ms2.Formats.Options;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

[DataFixture]
public sealed class GameOptionApplyHookTests
{
    sealed class FakeTab : IOptionTab
    {
        public readonly Dictionary<string, bool> Selected = new();
        public readonly Dictionary<string, float> Values = new();
        public readonly Dictionary<string, int> Index = new();
        public readonly Dictionary<string, string> Text = new();

        public bool? IsSelected(string n) => Selected.TryGetValue(n, out var v) ? v : null;
        public void SetSelected(string n, bool v) => Selected[n] = v;
        public float? GetValue(string n) => Values.TryGetValue(n, out var v) ? v : null;
        public void SetValue(string n, float v) => Values[n] = v;
        public int? GetSelectedIndex(string n) => Index.TryGetValue(n, out var v) ? v : null;
        public void SetSelectedIndex(string n, int v) => Index[n] = v;
        public string GetText(string n) => Text.TryGetValue(n, out var v) ? v : null;
        public void SetText(string n, string v) => Text[n] = v;
        public void SetEnabled(string n, bool v) { }
        public bool SetItemRows(string n, IReadOnlyList<(string Label, int Index)> r) => true;
        public void SetMenuRowCount(string n, int r) { }
        public int? GetSelectedItemIndex(string n) => null;
        public bool SetKeyRows(int c, int t, IReadOnlyList<KeyRow> r) => true;
        public bool SetClipShown(string n, bool v) => true;
        public bool SetResolutionRows(string n, IReadOnlyList<ResolutionRow> rows, int sel) => true;
        public int GetResolution(int type) => -1;
    }

    sealed class HookProbeHost : IGameOptionDialogHost
    {
        public readonly FakeTab T = new();
        public IOptionTab Tab => T;
        public GameOption Options { get; } = new(2);
        public GameOption.AccountCommunity AccountCommunity { get; set; } = new();
        public GameOption.CharacterFlag MouseControlFlag { get; } = GameOption.CharacterFlag.MouseControl();
        public GameOption.CharacterFlag LearningQuestFlag { get; } = GameOption.CharacterFlag.LearningQuest();
        public GameOption.GamePad GamePad { get; } = new();
        public Ms2.Formats.Options.PersonalInfoAgreement Agreement { get; } = new();
        public SoundFlag SoundFlag { get; } = new();
        public ScreenModes Modes { get; } = new(new[] { new DisplayMode(1920, 1080, 32) });

        public float CurrentScale = 1f;
        public readonly List<float> UiScaleRelayouts = new();
        public int LayoutResets;
        public readonly List<bool> BuddyMode20Calls = new();
        public readonly List<bool> RideModeCalls = new();
        public readonly List<bool> EnchantCalls = new();
        public readonly List<bool> ExpValueCalls = new();
        public readonly List<SoundVolumes> AppliedVolumes = new();
        public int InstrumentVolumeUpdates;
        public bool Playing;
        public (int Id, string Tag, OptionPage Listener)? PendingBox;

        public void UiScaleChanged(float scale)
        {
            if (GameOption.Interface.TryUpdateScale(ref CurrentScale, scale))
                UiScaleRelayouts.Add(CurrentScale);
        }
        public void ResetUiLayout() => LayoutResets++;
        public void SendBuddyMode20() => BuddyMode20Calls.Add(AccountCommunity.DisableBuddyRequest);
        public void SendRideMode(bool disableSingleRiding) => RideModeCalls.Add(disableSingleRiding);
        public void EnchantEffectChanged(bool on) => EnchantCalls.Add(on);
        public void ApplyStatus(GameOption.Status state) => ExpValueCalls.Add(state.DisplayExpValue);
        public bool InstrumentPlaying => Playing;
        public bool AppActive => true;
        public void ApplySoundVolumes(SoundVolumes volumes) => AppliedVolumes.Add(volumes);
        public void UpdateInstrumentVolume() => InstrumentVolumeUpdates++;
        public void PageMessageBox(int stringId, string tag, OptionPage listener) => PendingBox = (stringId, tag, listener);

        public void Invoke(string m, params object[] a) { }
        public string InvokeString(string m) => "";
        public void MessageBox(int id, string tag) { }
        public void Notice(int id) { }
        public void ResetBox(string t, string a, string c, string x) { }
        public string Common(int id) => "";
        public string CommonByKey(string k) => k;
        public string FormatStringId(int id, params object[] a) => "";
        public void SetApplyEnabled(bool e) { }
        public void CloseDialog() { }
        public bool IsClosed => false;
        public bool IsFeatureEnabled(int f) => false;
        public int BuildNumber => 0x32;
        public string Locale => "en";
        public int SceneId => 0;
        public bool GuideRestricted(int n) => false;
        public bool QuickSlotsBound => true;
        public void SaveGameSettings() { }
        public void SaveCharacterSettings() { }
        public void OpenSecondaryPassword() { }
        public bool AgreementRedCircle => false;
        public void SetGamepadEnabled(GameOption.GamePad stored, bool use, bool notify) => stored.Use = use;
        public void SendAgreement(int group) { }
        public void RefreshAgreementReminders() { }
        public void OpenAgreementDetail() { }
        public string AdapterName => "GPU";
        public int BenchmarkLevel => 1;
        public bool IsHdrSupported(int l) => false;
        public bool IsShimmerSupported(int l) => false;
        public XDocument DefaultGameDocument => null;
        public XDocument DefaultAccountDocument => null;
        public (int Width, int Height) ScreenSize => (1920, 1080);
        public bool MessageBoxFree => true;
        public void ApplyWindow(WindowRequest r) { }
        public void SetQuality(GameOption.Graphic s, int q) => s.Quality = q;
        public void SetHdr(GameOption.Graphic s, bool on) => s.DisplayHdr = on;
        public void SetShimmer(GameOption.Graphic s, bool on) => s.DisplayShimmer = on;
        public void SetEffectStep(int s) { }
        public void SetMultisampling(GameOption.Graphic s, int fbMode) { }
        public void SetVsync(GameOption.Graphic s, bool on) { }
        public void ShowFrameRate(bool s) { }
        public bool MouseCameraMode => false;
        public IKeyTable Keys => null;
        public IQuickSlots QuickSlots => null;
        public void ApplyCamera(GameOption.Camera c) { }
        public void ApplyInterface(GameOption.Interface s) { }
        public void SetMouseControl(bool on) { }
        public void NextMessageBox() { }
        public void ResetMessageBox(string padArg, Func<int, string, bool> callback) { }
        public void NotifyChangeGameOptionInput(int id) { }
        public int Region => 0;
        public GameOptionLocale.Row LocaleData => new("KR", Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>());
        public int RunningVoice => 0;
        public bool FileExists(string path) => false;
        public void TextNotice(string text) { }
    }

    [Test]
    public void ExpBarAndAdventureBar_SetPointVisible_UpdatesShowPoint()
    {
        var exp = new ExpBarController();
        var adv = new AdventureLevelExpBarController();
        Assert.That(exp.ShowPoint, Is.True);
        Assert.That(adv.ShowPoint, Is.True);

        exp.SetPointVisible(false);
        adv.SetPointVisible(false);
        Assert.That(exp.ShowPoint, Is.False);
        Assert.That(adv.ShowPoint, Is.False);

        exp.SetPointVisible(true);
        adv.SetPointVisible(true);
        Assert.That(exp.ShowPoint, Is.True);
        Assert.That(adv.ShowPoint, Is.True);
    }

    [Test, GameData]
    public void ExpBars_SetPointVisible_TogglesPointClipInLoadedMovie()
    {
        var m = HudTests.Model();
        m.Features.Add(AdventureLevelExpBarController.Feature);

        var exp = new ExpBarController();
        var expHost = HudTests.Load(exp, m);
        var expPoint = expHost.Child("m_point");
        Assert.That(expPoint, Is.Not.Null);
        Assert.That(expHost.Get(expPoint, "visible"), Is.EqualTo(true));
        exp.SetPointVisible(false);
        Assert.That(expHost.Get(expPoint, "visible"), Is.EqualTo(false));
        exp.SetPointVisible(true);
        Assert.That(expHost.Get(expPoint, "visible"), Is.EqualTo(true));

        var adv = new AdventureLevelExpBarController();
        var advHost = HudTests.Load(adv, m);
        var advPoint = advHost.Child("m_point");
        Assert.That(advPoint, Is.Not.Null);
        Assert.That(advHost.Get(advPoint, "visible"), Is.EqualTo(true));
        adv.SetPointVisible(false);
        Assert.That(advHost.Get(advPoint, "visible"), Is.EqualTo(false));
        adv.SetPointVisible(true);
        Assert.That(advHost.Get(advPoint, "visible"), Is.EqualTo(true));
    }

    [Test]
    public void TryUpdateScale_ClampsRangeAndReportsOnlyRealChanges()
    {
        float cur = 1f;
        Assert.That(GameOption.Interface.TryUpdateScale(ref cur, 1f), Is.False, "unchanged scale must not trigger relayout");
        Assert.That(GameOption.Interface.TryUpdateScale(ref cur, 0f), Is.False, "non-positive defaults to 1.0 (unchanged)");
        Assert.That(GameOption.Interface.TryUpdateScale(ref cur, 0.9f), Is.True);
        Assert.That(cur, Is.EqualTo(0.9f).Within(1e-5f));
        Assert.That(GameOption.Interface.TryUpdateScale(ref cur, 0.9f), Is.False, "repeat of same scale must not trigger relayout");
        Assert.That(GameOption.Interface.TryUpdateScale(ref cur, 0.5f), Is.True);
        Assert.That(cur, Is.EqualTo(0.5f).Within(1e-5f), "0.5 is the smallest option; a window narrower than 3840 applies it no lower than UiScale.MinOption");
        Assert.That(GameOption.Interface.TryUpdateScale(ref cur, 0.4f), Is.False, "both clamp to 0.5 (no real change)");
        Assert.That(GameOption.Interface.TryUpdateScale(ref cur, 2.0f), Is.True);
        Assert.That(cur, Is.EqualTo(1.2f).Within(1e-5f), "clamped to 1.2 maximum");
    }

    [Test]
    public void AllSevenOptionApplyHooks_FireWithClientArgumentsAndSkipUnchanged()
    {
        var host = new HookProbeHost();
        host.Options.SoundOption.MainSoundStep = 10;
        host.Options.SoundOption.BgmSoundStep = 8;
        var dlg = new GameOptionDialog(host);
        dlg.OnLoadComplete();

        OptionPage OpenTab(int key)
        {
            dlg.Call("OnOpenTab", key);
            dlg.Call("OnTabInit", key);
            return dlg.Page(key);
        }

        // 1. InterfaceOptionPage: ResetUiLayout (confirm box & defaults) + UiScaleChanged (relayout only on real change)
        var iface = (InterfaceOptionPage)OpenTab(2);
        iface.OnMovieCall("onResetUILayout", Array.Empty<object>());
        Assert.That(host.PendingBox?.Tag, Is.EqualTo("resetSwfLayout"));
        host.PendingBox?.Listener.OnMessage("resetSwfLayout", 1); // cancel
        Assert.That(host.LayoutResets, Is.EqualTo(0));
        host.PendingBox?.Listener.OnMessage("resetSwfLayout", 0); // confirm
        Assert.That(host.LayoutResets, Is.EqualTo(1));

        // SaveAll with unchanged UIScale (1.0) triggers 0 relayouts
        dlg.SaveAll();
        Assert.That(host.UiScaleRelayouts, Is.Empty, "unchanged UIScale must not relayout");

        // Change m_sliderUI to 110 -> UIScale = (200 - 110)/100 = 0.9 -> 1 relayout; repeat Apply -> still 1
        host.T.SetValue("m_sliderUI", 110f);
        iface.ReadControls();
        dlg.SaveAll();
        Assert.That(host.UiScaleRelayouts, Has.Count.EqualTo(1));
        Assert.That(host.UiScaleRelayouts[0], Is.EqualTo(0.9f).Within(1e-5f));
        dlg.SaveAll();
        Assert.That(host.UiScaleRelayouts, Has.Count.EqualTo(1));

        // ResetToDefaults resets layout once
        iface.ResetToDefaults();
        Assert.That(host.LayoutResets, Is.EqualTo(2));

        // 2 & 3. CommunityOptionPage: SendBuddyMode20 (auto-reject) and SendRideMode (only when DisableSingleRiding changes)
        var comm = (CommunityOptionPage)OpenTab(5);
        host.BuddyMode20Calls.Clear();
        host.RideModeCalls.Clear();
        host.T.SetSelected("m_disableBuddyRequest", true);
        host.T.SetSelected("m_disableSingleRiding", true);
        comm.ReadControls();
        dlg.SaveAll();
        Assert.That(host.BuddyMode20Calls, Is.EqualTo(new[] { true }));
        Assert.That(host.RideModeCalls, Is.EqualTo(new[] { true }));
        // Second Apply with unchanged DisableSingleRiding does not resend RideMode
        dlg.SaveAll();
        Assert.That(host.RideModeCalls, Has.Count.EqualTo(1));

        // 4. StatusOptionPage: ApplyStatus carries DisplayExpValue
        var status = (StatusOptionPage)OpenTab(3);
        host.ExpValueCalls.Clear();
        host.T.SetSelected("m_displayExpValue", false);
        status.ReadControls();
        dlg.SaveAll();
        Assert.That(host.ExpValueCalls, Is.EqualTo(new[] { false }));

        // 5. GraphicOptionPage: EnchantEffectChanged fires only when ShowEnchantEffect changes
        var graphic = (GraphicOptionPage)OpenTab(6);
        host.EnchantCalls.Clear();
        host.T.SetSelected("m_enchantEffect", false);
        graphic.ReadControls();
        dlg.SaveAll();
        Assert.That(host.EnchantCalls, Is.EqualTo(new[] { false }));
        dlg.SaveAll();
        Assert.That(host.EnchantCalls, Has.Count.EqualTo(1));

        // 6 & 7. SoundOptionPage: InstrumentPlaying feeds ApplySoundVolumes once, then UpdateInstrumentVolume once
        var sound = (SoundOptionPage)OpenTab(7);
        host.AppliedVolumes.Clear();
        host.InstrumentVolumeUpdates = 0;
        host.Playing = false;
        sound.Save();
        Assert.That(host.AppliedVolumes, Has.Count.EqualTo(1));
        Assert.That(host.InstrumentVolumeUpdates, Is.EqualTo(1));
        var idleVolumes = host.AppliedVolumes[0];

        host.Playing = true;
        sound.Save();
        Assert.That(host.AppliedVolumes, Has.Count.EqualTo(2));
        Assert.That(host.InstrumentVolumeUpdates, Is.EqualTo(2));
        Assert.That(host.AppliedVolumes[1].Category[2], Is.EqualTo(0f), "performing instrument mutes BGM via InstrumentPlaying");
        Assert.That(idleVolumes.Category[2], Is.GreaterThan(0f));
    }

    [Test]
    public void BuddyAutoRejectAndRideOptionRequests_EncodeClientWire()
    {
        var bw = new ByteWriter();
        new BuddyAutoRejectRequest(true).Write(bw);
        var bReader = new ByteReader(bw.ToArray());
        Assert.That(bReader.ReadByte(), Is.EqualTo(20));
        Assert.That(bReader.ReadInt(), Is.EqualTo(1));

        var rw = new ByteWriter();
        new RideOptionRequest(1).Write(rw);
        var rReader = new ByteReader(rw.ToArray());
        Assert.That(rReader.ReadByte(), Is.EqualTo(6));
        Assert.That(rReader.ReadByte(), Is.EqualTo(1));
    }
}
