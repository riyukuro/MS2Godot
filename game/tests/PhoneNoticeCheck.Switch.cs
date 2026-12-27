using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui;
using Ms2.Ui.Accessibility;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary><c>--part switch</c>: the option "Original windows" changed to and fro while each notice is up, on a phone and with
/// <c>--form pc</c>: the other form shows it at once, and it goes on.</summary>
public partial class PhoneNoticeDriver
{
    void Choose(bool original)
    {
        Settings.OriginalInventory = original;
        typeof(HudScene).GetMethod("ShowNativeParts", Private, Type.EmptyTypes)!.Invoke(hud, null);
    }

    /// <summary>The movie shows letters.</summary>
    static bool Letters(MovieDialog movie) => movie?.Host?.Entity is AsContainer of && Texts(of).Any(f =>
    {
        if (f.Text.Trim().Length == 0 || !f.EffectivelyVisible) return false;
        for (AsDisplayObject o = f; o != null; o = o.Parent) if (o.alpha < .05) return false;
        return true;
    });

    /// <summary>The field says its own name some time after it is there: nothing is up for two seconds.</summary>
    async Task Quiet()
    {
        double quiet = 0;
        for (int i = 0; i < 160 && quiet < 2; i++)
        {
            await Seconds(.25);
            quiet = OnScreen().Length == 0 ? quiet + .25 : 0;
        }
        Check(quiet >= 2, "the field's own name ends by itself: " + string.Join("; ", OnScreen()));
    }

    /// <summary>What would be said by the system's voice.</summary>
    sealed class Voice : ITtsBackend
    {
        public readonly System.Collections.Generic.List<string> Lines = [];
        public bool Available => true;
        public System.Collections.Generic.IReadOnlyList<TtsVoice> Voices { get; } = [new("one", "one", "en")];
        public void Speak(string text, string voiceId, int volume, float pitch, float rate, long utteranceId, bool interrupt) => Lines.Add(text);
        public void Stop() { }
    }

    async Task Switch(string[] texts, bool phone)
    {
        bool was = Settings.OriginalInventory;
        var said = new Voice();
        GameTts.SetBackendForCheck(said);
        (Settings.Tts, Settings.TtsNotices, Settings.TtsChat) = (true, true, false);
        if (Part == null) Choose(false);
        await Quiet();
        WhisperNotifyController notes = null;
        var toasts = Call<RewardNotifyController>("EnsureRewardNotify");
        using var caption = new SaidCaption(hud);
        using var offers = new SaidOffers(Field<SmartPushManager>("smartPushManager"));
        var strip = Field<SmartPushStripController>("smartPushStrip");
        var top = Field<UpperHudController>("upperHudSide");
        (string Name, string Movie, Action Show, Func<bool> Up)[] all =
        [
            ("lines", "systemText", () => { Show(SystemTextController.Warning2, texts[0]); Show(SystemTextController.Gm, texts[1]); }, () => OnScreen().Length > 0),
            ("announcement", "topLayer", () => hud.TopLayer.ShowMessage(texts[1], 9000), () => hud.TopLayer.Native is { Frame: >= 0 }),
            ("ticker", "communityPopup", () => hud.CommunityPopup.Show(texts[0], ""), () => hud.CommunityPopup.Native != null && hud.CommunityPopupUp),
            ("caption", "actionTooltip", () => caption.Say(texts[0][..Math.Min(texts[0].Length, 30)]), () => hud.ActionTooltip.Native is { Frame: >= 0 and < NativeActionTooltip.Gone }),
            ("offers", "smartPushMovie", () => offers.Up = offers.On = true, () => strip.Native is { Buttons.Count: 2 } n && n.Buttons.Any(b => b.Active)),
            ("notes", "whisperNotifyMovie", () => { notes = Field<WhisperNotifyController>("whisperNotify"); notes.AddWhisper(77100, texts[0], ""); notes.AddSystemWhisper("boss", "", texts[1]); },
                () => notes.Native is { } n && n.Rows.Any(r => r.Alpha > .5)),
            ("top", "upperHud", () => { Menu("Menu"); top.SetNotice(texts[0]); }, () => top.Native is { NoticeRun.Length: > 0 } && MovieDialog.IsViewShown(Field<MovieDialog>("upperHud"))),
            ("toast", "rewardNotifyMovie", () => { toasts.ShowMoney(12345678, 5); toasts.ShowSkillLevelUp(); }, () => toasts.Native is { Shown: not null }),
        ];
        string only = MailWindowCheck.Arg("--only");
        foreach (var (name, movie, show, up) in all)
        {
            if (only != null && only != name) continue;
            said.Lines.Clear();
            show();
            await Seconds(name == "ticker" ? 5 : .9);
            foreach (bool original in new[] { false, true, false })
            {
                if (original != Settings.OriginalInventory) { Choose(original); await Seconds(.35); }
                if (name == "top" && phone) { await Seconds(2); Menu("Menu"); await Seconds(.6); }     // the controls are laid out anew, without the menu
                var dialog = Field<MovieDialog>(movie);
                bool native = dialog?.Host.Controller is UiController { PartHost: not null };
                await Shot($"switch-{name}-{(original ? "movie" : native ? "own" : "own-wrong")}");
                GD.Print($"phone notice switch {name}: original {original}, drawn by the {(native ? "engine" : "movie")}");
                Check(dialog != null && native != original, $"switch {name}: the option {original} shows the other form at once");
                // a toast taken up in its first moment writes its letters a few frames later, as in its own timeline
                for (int i = 0; i < 20 && original && !Letters(dialog); i++) await Seconds(.05);
                Check(original ? Letters(dialog) : up(), $"switch {name}: it is still up with the option {original}");
                if (name == "offers") Check(((RectD)typeof(HudScene).GetField("smartPushBox", Private)!.GetValue(hud)!).W > 0 == (phone && !original), $"switch offers: the others keep off its row only on a phone, option {original}");
            }
            string[] read = name switch
            {
                "lines" => [texts[0], texts[1]],
                "announcement" or "notes" => [texts[1]],        // a player's whisper is read as chat
                "ticker" => [texts[0]],
                _ => [],
            };
            Check(said.Lines.SequenceEqual(read.Select(TtsSpeaker.PlainText)), $"switch {name}: read aloud once each: " + string.Join(" | ", said.Lines));
            if (name == "ticker") hud.CommunityPopup.Close();
            if (name == "caption") caption.Take();
            if (name == "top") { top.SetNotice(""); Menu("None"); }
            if (name == "offers") offers.Up = false;
            if (name == "toast") for (int i = 0; i < 40 && toasts.Native?.Shown != null; i++) toasts.Native.Complete();
            bool runsOut = name == "ticker" || name == "top" && !phone;       // they run out to the end of their line first
            for (int i = 0; i < 60 && !runsOut && up(); i++) await Seconds(.25);
            Check(runsOut || !up(), $"switch {name}: it ends by itself afterwards");
        }
        (Settings.Tts, Settings.TtsNotices) = (false, false);
        GameTts.SetBackendForCheck(null);
        if (only is null or "tab") await SwitchTab(phone);
        Settings.OriginalInventory = was;
    }

    /// <summary>The notice page stays open; the page itself is not asked for. The engine's page on a phone goes with the
    /// menu, and the menu goes before the options can be reached: there it opens anew in each form.</summary>
    async Task SwitchTab(bool phone)
    {
        var tab = Field<MovieDialog>("notice")?.Host.Controller as NoticeDialogController;
        Check(tab?.Native != null, "switch tab: it is native");
        if (tab?.Native == null) return;
        tab.Service = new WebBrowserService();
        tab.NoticeUrl = "";
        if (!phone) await Toggle();
        foreach (bool original in new[] { false, true, false })
        {
            if (original != Settings.OriginalInventory) { Choose(original); await Seconds(.35); }
            if (phone)
            {
                await Seconds(2);       // the controls are laid out anew beside the other form's map
                Check(!tab.IsOpen, $"switch tab: closed without the menu, option {original}");
                Menu("Menu");
                await Seconds(.6);
                await Toggle();
            }
            await Shot($"switch-tab-{(original ? "movie" : "own")}");
            GD.Print($"phone notice switch tab: original {original}, drawn by the {(tab.Native != null ? "engine" : "movie")}, open {tab.IsOpen}");
            Check((tab.Native == null) == original, $"switch tab: the option {original} shows the other form at once");
            Check(tab.IsOpen, $"switch tab: open with the option {original}");
            if (!phone) continue;
            Menu("None");
            await Seconds(.8);
            Check(tab.IsOpen == original, $"switch tab: the engine's goes with the menu, the movie's stays, option {original}");
            if (tab.IsOpen) await Toggle();
        }
        if (phone) return;
        await Toggle();
        Check(!tab.IsOpen, "switch tab: it closes afterwards");

        async Task Toggle()
        {
            tab.ToggleShowHide();
            await Seconds(.8);
        }
    }

    /// <summary>The compact controls open one of their pieces, or none; nothing happens with the client's own places.</summary>
    void Menu(string which)
    {
        var open = typeof(HudScene).GetMethod("SetTouchOpen", Private);
        open.Invoke(hud, [Enum.Parse(open.GetParameters()[0].ParameterType, which)]);
    }
}
