using System.Xml.Linq;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The settings of a chat tab as the engine draws them and as a phone's page, over the real chat window: the same values as the
/// movie's, and what is applied goes into the tab.</summary>
public partial class HudTests
{
    /// <summary>The chat window with the settings of its new tab open in the own window.</summary>
    sealed class TabHand
    {
        public readonly TabRig Rig = new();
        public ProgressHand Hand;
        public ChatTabView View;
        readonly bool phone;

        public TabHand(bool phone, PhoneScreen? screen = null, double text = 1)
        {
            this.phone = phone;
            Rig.Log.OpenNewTabDialog = () =>
            {
                var c = Rig.Dialog = new TalkPanelSettingController { Browser = Rig.Log, ShowBox = Rig.Boxes.Add };
                void Take(ChatTabView v) => c.Native = View = v;
                Hand = new(c, Rig.M, phone, () => { Take(new()); var h = new ChatTabWindowHost(c, View, () => Take(null)); return (h, h.Window); },
                    kit => { Take(new()); var page = new PhoneChatTabWindow(kit, View); return (page, new PhoneChatTabHost(c, page, () => Take(null))); }, screen, text);
            };
            Rig.Window.AddAdditiveTab();
        }

        public void Press(ChatSwitch s)
        {
            if (phone) { Hand.Tap("switch " + (int)s); Hand.Run(0.5); return; }
            var w = (ChatTabWindow)Hand.Pc;
            for (int i = 0; i < w.List.Count; i++) if (w.RowAt(i) == (ChatTabRow.Switch, s)) { w.List.Bar.MoveTo((int)Math.Min(w.List.Bar.Last, w.List.Top(i))); w.MarkAll(); }
            Hand.Click(ChatTabSpot.Switch, (int)s);
        }
        public void Press(ChatTabSpot spot, string part) { if (phone) { Hand.Tap(part); Hand.Run(0.5); } else Hand.Click(spot); }
        public string Name { get => View.Line.Text; set { View.Line.SetText(value); View.NameTyped(); } }
    }

    static readonly string[] MovieSwitches = ["m_subjectAll", "m_super", "m_world", "m_channel", "m_social", "m_party", "m_guild", "m_club", "m_partyInvite", "m_dungeonHelp", "m_whisper",
        "m_requireAll", "m_meso", "m_merat", "m_exp", "m_item", "m_token", "m_auth", "m_noticeAll", "m_user", "m_community", "m_noticeFriend", "m_noticeGuild", "m_noticeParty", "m_noticeClub", "m_noticeMentoring", "m_noticeEtc", "m_trade",
        "m_systemAll", "m_event", "m_notice"];

    [Test, GameData]
    public void TheTabsSettingsStandWhereTheirMovieDoes()
    {
        var own = new TabHand(false);
        var movie = new TabRig();
        movie.Window.AddAdditiveTab();
        movie.Dialog.Layout(1920, 1080);
        var e = (AsDisplayObject)movie.DialogHost.Entity;
        var (w, h) = own.View.CentredSize;
        Assert.That(((1920 - w) / 2, (1080 - h) / 2), Is.EqualTo((e.x, e.y)).Within(.01), $"the movie is {movie.DialogHost.Get(e, "width")} x {movie.DialogHost.Get(e, "height")}");
    }

    [Test, GameData]
    public void TheSwitchesOfATabMoveTogetherAsTheOriginals([Values] bool phone)
    {
        var movie = new TabRig();
        movie.Window.AddAdditiveTab();
        var own = new TabHand(phone);
        var h = movie.DialogHost;
        bool Movies(ChatSwitch s) => Rt.ToBoolean(h.Get(movie.Box(MovieSwitches[(int)s]), "selected"));
        void Same(string when)
        {
            for (var s = ChatSwitch.TalkAll; s <= ChatSwitch.SystemNotice; s++)
                if (own.View.Has(s)) Assert.That(own.View.On(s), Is.EqualTo(Movies(s)), $"{when}: {s}");
        }
        Same("at first");
        for (var s = ChatSwitch.TalkAll; s <= ChatSwitch.SystemNotice; s++)
            Assert.That(own.View.Has(s), Is.EqualTo(movie.Box(MovieSwitches[(int)s]) is AsDisplayObject { visible: true }), $"{s} is in the list as in the original's");
        // a walk that is the same in every run: each switch comes about four times
        var random = new Random(4);
        for (int i = 0; i < 120; i++)
        {
            var s = (ChatSwitch)random.Next(ChatTabView.Count);
            if (!own.View.Has(s)) continue;
            var b = (AsDisplayObject)movie.Box(MovieSwitches[(int)s]);
            foreach (var kind in new[] { "rollOver", "mouseDown", "mouseUp", "click" }) h.Invoke(b, "dispatchEvent", h.RT.Construct(h.RT.GetClass("flash.events.MouseEvent"), [kind]));
            h.Player.Tick();
            own.Press(s);
            Same($"press {i} on {s}");
        }
        own.Hand.Close();
    }

    [Test, GameData]
    public void WhatIsChosenGoesIntoTheTabOnce([Values] bool phone)
    {
        var r = new TabHand(phone);
        var tab = r.Rig.Window.CurrentTab;
        Assert.That(r.Name, Is.EqualTo(tab.Name));
        Assert.That(r.View.CanApply, Is.False, "nothing to apply yet");
        r.Press(ChatTabSpot.Apply, "apply");
        Assert.That(r.Rig.Boxes, Is.Empty);
        r.Press(ChatTabSpot.HideDamage, "hide");
        r.Press(ChatTabSpot.Entire, "entire");
        r.View.PickAlpha(0.25);
        r.View.PickFont(1);
        r.Press(ChatSwitch.World);
        r.Press(ChatSwitch.Trade);
        r.Name = "T2";
        var before = tab.Panel["Subject", "world"];
        Assert.That((before, r.View.CanApply), Is.EqualTo((1, true)));
        r.Press(ChatTabSpot.Apply, "apply");
        Assert.That(tab.Name, Is.EqualTo("T2"));
        Assert.That((tab.Panel["Subject", "world"], tab.Panel["Notice", "trade"], tab.Panel["Subject", "guild"]), Is.EqualTo((0, 0, 1)));
        Assert.That((r.Rig.Log.Global, tab.Screen.FontSize, tab.Screen.BackgroundAlpha, tab.Screen.ShowDamage), Is.EqualTo((false, ChatTabView.MostFont, 25, 0)));
        Assert.That(r.Rig.Dialog.IsClosed, Is.False, "it stays open");
        // a name that is taken: the box, and the window stays
        const string other = "Other";
        r.Rig.Window.RenameTab(r.Rig.Window.Tabs.First(t => t != tab).Name, other);
        r.Name = other;
        r.Press(ChatTabSpot.Accept, "accept");
        r.Hand.Run(1);
        Assert.That((r.Rig.Boxes.Count, r.Rig.Dialog.IsClosed, tab.Name), Is.EqualTo((1, false, "T2")));
        r.Name = "T3";
        r.Press(ChatTabSpot.Accept, "accept");
        r.Hand.Run(1);
        Assert.That((tab.Name, r.Rig.Dialog.IsClosed, r.Rig.Log.NewTabMode), Is.EqualTo(("T3", true, 0)));
    }

    /// <summary>What is applied is applied: the button is off until the next change.</summary>
    [Test, GameData]
    public void ApplyIsOffAfterItWasPressed([Values] bool phone)
    {
        var r = new TabHand(phone);
        r.Press(ChatTabSpot.HideDamage, "hide");
        Assert.That(r.View.CanApply, Is.True);
        r.Press(ChatTabSpot.Apply, "apply");
        Assert.That(r.View.CanApply, Is.False);
        r.Hand.Run(0.5);
        r.Press(ChatSwitch.World);
        Assert.That(r.View.CanApply, Is.True);
        r.Hand.Close();
    }

    /// <summary>The names as the original's field takes them, seen in it: letters of another alphabet count twice, and one more is taken as
    /// long as the count is under six.</summary>
    [Test, GameData]
    public void TheNameTakesAsManyLettersAsTheOriginals([Values] bool phone)
    {
        var r = new TabHand(phone);
        var line = r.View.Line;
        var field = line is NativeTextField n ? n.Field : ((PhoneTextLine)line).Field;
        const string ga = "\uAC00", na = "\uB098", da = "\uB2E4", ra = "\uB77C";
        foreach (var (has, at, typed, then) in new[]
        {
            ("", 0, "abcdefgh", "abcdef"), ("", 0, ga + na + da + ra, ga + na + da), (ga + na + "1", 3, "ab", ga + na + "1a"), (ga + na + "1", 0, "ab", "a" + ga + na + "1"),
            ("N", 1, ga + na + da + ra, "N" + ga + na + da), ("a" + ga + na + "1", 4, "c", "a" + ga + na + "1"),
        })
        {
            r.View.SetName(has);
            field.setSelection(at, at);
            foreach (char c in typed) field.TypeText(c.ToString());
            Assert.That(r.Name, Is.EqualTo(then), $"{typed} typed into {has} at {at}");
        }
        r.Hand.Close();
    }

    [Test, GameData]
    public void ClosingTheOwnTabSettingsForgetsATabThatWasNeverApplied([Values] bool phone, [Values] bool applied, [Values] bool switched)
    {
        var r = new TabHand(phone);
        string made = r.Rig.Window.CurrentTab.Name;
        if (applied) { r.Press(ChatTabSpot.HideDamage, "hide"); r.Press(ChatTabSpot.Apply, "apply"); }
        // the other form in its place: neither closes it nor forgets that it was applied
        if (switched) r.Hand.Switch(phone, r.Rig.Dialog.ShowAgain);
        Assert.That(r.Rig.Window.Tabs.Any(t => t.Name == made), Is.True);
        Assert.That(r.Rig.Dialog.EscapeKey(), Is.True);
        Assert.That(r.Rig.Window.Tabs.Any(t => t.Name == made), Is.EqualTo(applied));
        Assert.That(r.Rig.Log.NewTabMode, Is.Zero);
    }

    /// <summary>The other form takes the place of the open window: what was changed and not applied stays in it, and only in it.</summary>
    [Test, GameData]
    public void WhatWasNotAppliedStaysWhenTheOtherFormTakesThePlace([Values] bool phone, [Values] bool entire)
    {
        var r = new TabHand(phone);
        var (tab, log) = (r.Rig.Window.CurrentTab, r.Rig.Log);
        var (name, before) = (tab.Name, (log.Global, log.GlobalScreen.FontSize, log.GlobalScreen.BackgroundAlpha, log.GlobalScreen.ShowDamage));
        if (r.View.Entire != entire) r.Press(ChatTabSpot.Entire, "entire");
        r.Press(ChatTabSpot.HideDamage, "hide");
        r.Press(ChatSwitch.World);
        r.View.SetAlpha(25);
        r.View.SetFont(ChatTabView.MostFont);
        r.Name = "T2";
        r.Hand.Switch(!phone, r.Rig.Dialog.ShowAgain);
        Assert.That((r.View.Name, r.View.Entire, r.View.ShowsDamage, r.View.On(ChatSwitch.World), r.View.On(ChatSwitch.Guild), r.View.Alpha, r.View.FontSize, r.View.CanApply),
            Is.EqualTo(("T2", entire, false, false, true, 25, ChatTabView.MostFont, true)));
        Assert.That((tab.Name, tab.Panel["Subject", "world"]), Is.EqualTo((name, 1)), "nothing was applied");
        Assert.That((log.Global, log.GlobalScreen.FontSize, log.GlobalScreen.BackgroundAlpha, log.GlobalScreen.ShowDamage), Is.EqualTo(before), "nor to the other tabs");
        r.Hand.Close();
    }

    [Test, GameData]
    public void TheSlidersFollowTheMouse()
    {
        var r = new TabHand(false);
        var w = (ChatTabWindow)r.Hand.Pc;
        foreach (var (spot, least, most) in new[] { (ChatTabSpot.Alpha, 0, ChatTabView.MostAlpha), (ChatTabSpot.Font, ChatTabView.LeastFont, ChatTabView.MostFont) })
        {
            int Value() => spot == ChatTabSpot.Alpha ? r.View.Alpha : r.View.FontSize;
            var p = w.PlaceOf(new((int)spot, 0)).Value;
            double y = p.Y + p.Height / 2;
            w.MouseDown(p.X + 1, y);
            Assert.That(Value(), Is.EqualTo(least));
            Assert.That(w.Held, Is.Not.Null);
            Assert.That((w.Held.Value.Slider, w.Held.Value.Value), Is.EqualTo((spot, spot == ChatTabSpot.Alpha ? "0%" : least + "pt")));
            w.MouseMove(p.X + p.Width / 2, y);
            Assert.That(Value(), Is.InRange((least + most) / 2 - 1, (least + most) / 2 + 2));
            w.MouseMove(p.X + p.Width + 60, y + 40);
            Assert.That(Value(), Is.EqualTo(most));
            w.MouseUp(p.X + p.Width + 60, y + 40, false);
            Assert.That(w.Held, Is.Null);
        }
        r.Hand.PadReachesAll();
        r.Hand.RestsForNothing();
        r.Hand.Close();
    }

    [Test, GameData]
    public void TheTabSettingsFitEveryPhone([Values(0, 1, 2)] int screen, [Values(1, 1.5, 2)] double text)
    {
        PhoneScreen[] screens = [new(3120, 1440, 512, 145), new(2400, 1080, 393, 100), new(1280, 720, 267, 60)];
        var r = new TabHand(true, screens[screen], text);
        r.Hand.PartsFit("the settings");
        r.Hand.RestsForNothing();
        r.Hand.Close();
    }
}
