using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Net.Wire;
using Ms2.Ui.Phone;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The windows of the emotes as the engine draws them and as a phone's panel, over their real controllers: the same list as the
/// movie gets, one packet or one emote for each press, and parts only for what is near the view.</summary>
[DataFixture, NonParallelizable]
public class EmoteWindowTests
{
    const int Many = 160;

    sealed class Rig
    {
        public ProgressHand Hand;
        public UiController C;
        public EmoteView View;
        public readonly EmotionList List = new();
        public readonly List<IOutPacket> Sent = new();
        public readonly List<uint> Used = new(), Seen = new();
        public readonly List<(uint, int)> Quick = new();
        public PhoneEmoteWindow Page => (PhoneEmoteWindow)Hand.Page;
        public EmoteWindow Window => (EmoteWindow)Hand.Pc;

        public static Rig Of(bool couple, bool phone, int count = Many, bool gms2 = false, PhoneScreen? screen = null, double text = 1, int? chat = null, bool left = false, HashSet<uint> refused = null)
        {
            var r = new Rig();
            var model = ProgressData.Of.Model(50);
            r.List.Apply(new EmoteMessage.List([.. Enumerable.Range(0, count).Select(i => new EmoteEntry(Id(i), 1, i < 10, 0, i, i % 7 == 3))]), 0);
            static string Name(uint id) => (id % 2 == 0 ? "Even " : "Odd ") + id;
            void Take(EmoteView v) => r.View = v;
            if (couple)
            {
                var c = new CoupleActionDialogController(r.List)
                {
                    IsGms2 = gms2, Skill = Pair, ActionName = Name, Send = r.Sent.Add, UseSkill = r.Used.Add, HasCharacter = _ => true,
                    BuildSkillTooltip = id => new AsTooltip { ["skillDescription"] = "About " + id },
                };
                r.C = c;
                r.Make(model, phone, screen, text, chat, left, new EmoteView(true, gms2), v => { c.Native = v; Take(v); });
            }
            else
            {
                var c = new DynamicActionDialogController(r.List)
                {
                    IsGms2 = gms2, Skill = Skill, ActionName = Name, ActionKeyName = _ => "", Send = r.Sent.Add, UseSkill = r.Used.Add, PreviewAction = r.Seen.Add,
                    Reserved = id => ["/word" + id], LockedNow = () => refused == null ? null : refused.Contains,
                    BuildSkillTooltip = id => new AsTooltip { ["skillDescription"] = "About " + id },
                };
                r.C = c;
                r.Make(model, phone, screen, text, chat, left, new EmoteView(false, gms2), v => { c.Native = v; Take(v); });
            }
            return r;
        }

        void Make(UiModel model, bool phone, PhoneScreen? screen, double text, int? chat, bool left, EmoteView view, Action<EmoteView> take)
        {
            Hand = new(C, model, phone, () => { take(view); var h = new EmoteWindowHost(C, view, () => take(null)); return (h, h.Window); }, kit =>
            {
                take(view);
                var page = new PhoneEmoteWindow(kit, view, left, chat) { QuickSlots = 12, QuickFree = i => i != 2, PutQuick = (id, to) => Quick.Add((id, to)) };
                return (page, new PhoneEmoteHost(C, page, () => take(null)));
            }, screen, text);
        }
    }

    static int Id(int i) => 1000 + i;
    static readonly Dictionary<uint, SkillData> skills = new();
    static SkillData Skill(uint id) { lock (skills) return skills.TryGetValue(id, out var s) ? s : skills[id] = new SkillData { Id = id, MainType = DynamicActionDialogController.DynamicActionMainType, Icon = $"icon{id}.png" }; }

    static readonly Dictionary<uint, SkillData> pairs = new();
    static SkillData Pair(uint id) { lock (pairs) return pairs.TryGetValue(id, out var s) ? s : pairs[id] = new SkillData { Id = id, MainType = CoupleActionDialogController.CoupleActionMainType, Icon = $"icon{id}.png" }; }

    static uint[] Shown(Rig r) => [.. r.View.Emotes.Select(e => e.Id)];

    /// <summary>The list is the movie's: the permanent ones first, then in the order they were learnt; the button turns it around, the
    /// other one leaves the favourites, and the search looks at the names.</summary>
    [Test, GameData, Combinatorial]
    public void TheListIsOrderedAndFilteredAsTheMovies([Values] bool couple, [Values] bool phone)
    {
        var r = Rig.Of(couple, phone);
        var all = Enumerable.Range(0, Many).Select(i => (uint)Id(i)).ToArray();
        // a second tap on the same button comes after a moment, as a finger's does
        void Again(string button) { r.Hand.Tap(button); r.Hand.Run(0.5); }
        Assert.That(Shown(r), Is.EqualTo(all));
        if (phone) Again("newest"); else r.Hand.Click(EmoteSpot.Order);
        Assert.That(Shown(r)[0], Is.EqualTo((uint)Id(Many - 1)));
        if (phone) Again("newest"); else r.Hand.Click(EmoteSpot.Order);
        Assert.That(Shown(r), Is.EqualTo(all));
        if (phone) Again("favorites"); else r.Hand.Click(EmoteSpot.FavoriteOnly);
        Assert.That(Shown(r), Is.EqualTo(all.Where((_, i) => i % 7 == 3).ToArray()));
        if (phone) Again("favorites"); else r.Hand.Click(EmoteSpot.FavoriteOnly);
        r.View.Line.SetText("Odd");
        if (phone) r.Page.SearchLeft(); else r.Hand.Click(EmoteSpot.Magnifier);
        Assert.That(Shown(r), Is.EqualTo(all.Where(i => i % 2 == 1).ToArray()));
        Assert.That(r.Sent.Concat<object>(r.Used.Cast<object>()), Is.Empty, "looking at the list asks the server for nothing");
        r.Hand.Close();
    }

    /// <summary>What a press leaves of a tooltip, and where the pointer is the one for text.</summary>
    [Test, GameData]
    public void AnEmoteKeepsItsTooltipWhenItIsPressed()
    {
        var r = Rig.Of(false, false);
        var w = r.Window;
        void To(EmoteSpot spot, int i) { var p = w.PlaceOf(new((int)spot, i)).Value; w.MouseMove(p.X + 5, p.Y + p.Height - 5); }
        To(EmoteSpot.Emote, 1);
        Assert.That((w.KeepsTooltip, w.TooltipWaits, w.Writes(w.Hover)), Is.EqualTo((true, false, false)));
        w.MouseDown(w.PlaceOf(w.Hover).Value.X + 5, w.PlaceOf(w.Hover).Value.Bottom - 5);
        Assert.That((w.Pressing, w.TooltipWaits), Is.EqualTo((true, false)));
        w.MouseGone();
        // every other part's goes, until the mouse was elsewhere
        To(EmoteSpot.Key, 1);
        var key = w.PlaceOf(w.Hover).Value;
        w.MouseDown(key.X + 5, key.Bottom - 5);
        Assert.That((w.KeepsTooltip, w.TooltipWaits), Is.EqualTo((false, true)));
        To(EmoteSpot.Emote, 2);
        Assert.That(w.TooltipWaits, Is.False);
        To(EmoteSpot.Key, 1);
        Assert.That(w.TooltipWaits, Is.False, "the button is still held, and the mouse came back");
        w.MouseGone();
        To(EmoteSpot.Search, 0);
        Assert.That(w.Writes(w.Hover), Is.True);
        r.Hand.Close();
    }

    [Test, GameData, Combinatorial]
    public void APressDoesTheEmoteOnceAndAStarAsksOnce([Values] bool couple, [Values] bool phone)
    {
        var r = Rig.Of(couple, phone);
        if (phone) r.Hand.Tap("emote 1001"); else r.Hand.Click(EmoteSpot.Emote, 1);
        Assert.That(r.Used, Is.EqualTo(new uint[] { 1001 }));
        r.Hand.Run(1);
        Assert.That(r.C.IsClosed, Is.EqualTo(couple), "only the emotes for two close their window");
        if (couple) r = Rig.Of(couple, phone);
        if (phone) { r.Hand.Run(0.5); r.Hand.Tap("details"); r.Hand.Tap("emote 1001"); r.Hand.Tap("favorite"); }
        else r.Hand.Click(EmoteSpot.Star, 1);
        Assert.That(r.Used, Has.Count.EqualTo(couple ? 0 : 1));
        Assert.That(r.Sent, Has.Count.EqualTo(1), "one packet for the star");
        Assert.That(r.View.Find(1001).Favorite, Is.True);
        r.Hand.Close();
    }

    /// <summary>The global version's windows do an emote at a double click: one click, two slow ones and one each on two emotes do nothing.</summary>
    [Test, GameData]
    public void InTheGlobalVersionAnEmoteTakesADoubleClick([Values] bool couple)
    {
        var r = Rig.Of(couple, false, gms2: true);
        uint now = 5000;
        r.Window.Now = () => now;
        r.Hand.Click(EmoteSpot.Emote, 1);
        now += 1000;
        r.Hand.Click(EmoteSpot.Emote, 1);
        now += 100;
        r.Hand.Click(EmoteSpot.Emote, 2);
        Assert.That(r.Used, Is.Empty);
        now += 100;
        r.Hand.Click(EmoteSpot.Emote, 2);
        Assert.That(r.Used, Is.EqualTo(new uint[] { 1002 }));
        r.Hand.Close();
    }

    [Test, GameData]
    public void AKeyIsWaitedForUntilAPressElsewhereOrEscape()
    {
        var r = Rig.Of(false, false);
        r.Hand.Click(EmoteSpot.Key, 2);
        Assert.That(r.View.Waiting, Is.EqualTo(1002u));
        Assert.That(r.C.EscapeKey(), Is.True);
        Assert.That((r.View.Waiting, r.C.IsClosed), Is.EqualTo((0u, false)));
        r.Hand.Click(EmoteSpot.Key, 2);
        r.Hand.Click(EmoteSpot.Key, 3);
        Assert.That(r.View.Waiting, Is.EqualTo(1003u));
        r.Hand.Click(EmoteSpot.Order);
        Assert.That(r.View.Waiting, Is.Zero);
        r.Hand.Close();
    }

    [Test, GameData]
    public void AnEmotePulledAwayIsASkillForAQuickSlotAndIsNotDone()
    {
        var refused = new HashSet<uint> { 1002 };
        var r = Rig.Of(false, false, gms2: true, refused: refused);
        var owner = (IQuickSkillOwner)r.C;
        Assert.That(owner.QuickSlotSkillOf(EmoteWindowHost.SlotName(1001)), Is.EqualTo(1001));
        Assert.That((owner.IsDragSlot(EmoteWindowHost.SlotName(1002)), owner.QuickSlotSkillOf(EmoteWindowHost.SlotName(1002))), Is.EqualTo((false, 0)), "a locked one stays");
        Assert.That(owner.QuickSlotSkillOf("slot.1001"), Is.Zero);
        var p = r.Window.PlaceOf(new((int)EmoteSpot.Emote, 1)).Value;
        var stage = new UiStage();
        stage.Add(r.Hand.PcHost.Player, () => (0, 0), () => 1);
        r.Hand.PcHost.Join(stage);
        r.Window.MouseDown(p.X + 20, p.Y + 20);
        r.Window.MouseMove(p.X + 60, p.Y + 20);
        Assert.That(((EmoteWindowHost)r.Hand.PcHost).DragEmote, Is.EqualTo(1001u));
        r.Window.MouseUp(p.X + 60, p.Y + 20, false);
        Assert.That(r.Used, Is.Empty);
        r.Hand.Close();
    }

    [Test, GameData]
    public void ThePhonesSheetPutsAnEmoteInAFreeQuickSlot()
    {
        var r = Rig.Of(false, true);
        r.Hand.Tap("details");
        r.Hand.Tap("emote 1004");
        Assert.That(r.Hand.Says(), Does.Contain("/word1004").And.Contain("About 1004"));
        r.Hand.Tap("quick slot");
        Assert.That((r.Hand.Has("quick 1"), r.Hand.Has("quick 2")), Is.EqualTo((true, false)), "one that is taken is not offered");
        r.Hand.Tap("quick 3");
        Assert.That(r.Quick, Is.EqualTo(new[] { (1004u, 3) }));
        Assert.That(r.Used, Is.Empty);
        r.Hand.Tap("emote 1005");
        r.Hand.Tap("preview");
        Assert.That((r.Seen.Single(), r.Used.Count), Is.EqualTo((1005u, 0)));
        r.Hand.Close();
    }

    [Test, GameData]
    public void TheGlobalWindowHasNoSearchNoOrderAndNoFavorites([Values] bool phone, [Values] bool couple)
    {
        var r = Rig.Of(couple, phone, gms2: true);
        if (phone) Assert.That(r.Hand.Has("favorites") || r.Hand.Has("newest"), Is.False);
        else foreach (var s in new[] { EmoteSpot.Search, EmoteSpot.Star, EmoteSpot.Order, EmoteSpot.FavoriteOnly }) Assert.That(r.Window.PlaceOf(new((int)s, 0)), Is.Null, s.ToString());
        Assert.That(r.View.Line, Is.Null);
        r.Hand.Close();
    }

    /// <summary>However long the list is, only the rows near the view have parts, and they are there wherever a swipe ends.</summary>
    [Test, GameData]
    public void OnlyWhatIsNearTheViewIsMade([Values] bool phone)
    {
        var r = Rig.Of(false, phone, 2000);
        if (!phone)
        {
            int count = r.Window.Places.Count;
            Assert.That(count, Is.LessThan(120));
            r.Window.Grid.Bar.MoveTo(int.MaxValue); r.Window.MarkAll();
            Assert.That(r.Window.PlaceOf(new((int)EmoteSpot.Emote, 1999)), Is.Not.Null);
            r.Hand.Close();
            return;
        }
        var l = r.Page.Grid.List;
        r.Page.Settle();
        double now = 0, x = l.View.X + l.View.W / 2, low = l.View.Y + l.View.H - 5, high = l.View.Y + 5;
        r.Page.Clock = () => now;
        for (int was = -1; was != l.Scroll.Offset;)
        {
            was = l.Scroll.Offset;
            r.Page.MouseDown(x, low);
            for (int i = 1; i <= 10; i++) { now += 1 / 60.0; r.Page.MouseMove(x, low + (high - low) * i / 10); }
            now += 0.5;
            r.Page.MouseUp(x, high, false);
            r.Page.Settle();
            Assert.That(l.Parts, Has.Count.LessThan(120));
            int top = l.Parts.Min(p => p.Box.Y), end = l.Parts.Max(p => p.Box.Bottom);
            Assert.That(top <= l.Scroll.Offset && end >= Math.Min(l.Content, l.Scroll.Offset + l.View.H), Is.True, $"{top} to {end} at {l.Scroll.Offset}");
        }
        r.Hand.Close();
    }

    static readonly PhoneScreen[] Screens = [new(3120, 1440, 512, 145), new(2400, 1080, 393, 100), new(1280, 720, 267, 60)];

    [Test, GameData, Combinatorial]
    public void ThePanelFitsEveryPhoneBesideTheChatAndOnEitherSide([Values(0, 1, 2)] int screen, [Values(1, 1.5, 2)] double text, [Values] bool left, [Values] bool chat)
    {
        var s = Screens[screen];
        int? edge = chat ? s.Width / 2 : null;
        var r = Rig.Of(false, true, screen: s, text: text, chat: edge, left: left);
        r.Hand.PartsFit("open");
        var w = r.Page.Window;
        if (chat) Assert.That(left ? w.Right <= edge || w.W <= r.Page.M.S(940) : w.X >= edge || w.W <= r.Page.M.S(940), Is.True, "beside the chat, or as narrow as it can be");
        Assert.That(left ? w.X - r.Page.M.SafeLeft : r.Page.M.SafeRight - w.Right, Is.InRange(-2 * r.Page.M.S(20), 2 * r.Page.M.Gap), $"at the side: {w} between {r.Page.M.SafeLeft} and {r.Page.M.SafeRight}");
        r.Hand.Tap("details"); r.Hand.Tap("emote 1000");
        r.Hand.PartsFit("about one");
        r.Hand.Tap("quick slot");
        r.Hand.PartsFit("the quick slots");
        r.Hand.Close();
    }

    [Test, GameData, Combinatorial]
    public void AtRestItCostsNothingAndAGamepadReachesAll([Values] bool couple, [Values] bool phone, [Values] bool gms2)
    {
        // the global window's page holds three rows
        var r = Rig.Of(couple, phone, gms2 ? 15 : 30, gms2);
        if (!phone) r.Hand.PadReachesAll();
        r.Hand.RestsForNothing();
        r.Hand.Close();
    }
}
