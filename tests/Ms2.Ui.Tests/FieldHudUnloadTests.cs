using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Model;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Runtime tests for every field-leave HUD overlay unload in CUIService::FUN_141adad20(0x620001d) (uiservice.cpp:872-898)
/// driven through <see cref="FieldHudUnload.Unload"/> from HudScene.WorldUnLoadComplete.
/// </summary>
public partial class HudTests
{
    sealed class CastListenerStub : ICastingEventListener
    {
        public int Cancelled, Finished;
        public void OnCastingCancelled() => Cancelled++;
        public void OnCastingFinished() => Finished++;
    }

    [Test, GameData]
    public void FieldHudUnloadHidesKillCountAndActionTooltipAndPopupMenu()
    {
        // 0x4e51 UIKillCount (uiservice.cpp:875, uikillcount.cpp:88)
        var kill = new KillCountController(1) { TickMs = () => 1000 };
        var killHost = LoadWithLibraries(kill, Model());
        kill.OnNpcKilled(isNpc: true, prevHp: 100, curHp: 0, dead: false, playerLevel: 50, mobLevel: 50);
        Assert.That(kill.Shown, Is.EqualTo(1));

        // 0x4e5c UIActionTooltip (uiservice.cpp:880, uiactiontooltip.cpp:122)
        var tip = new ActionTooltipController
        {
            HasPlayer = () => true,
            Current = () => 0x14,
            Caption = () => "Talk",
        };
        var tipHost = Load(tip, Model());
        tip.Refresh();
        Assert.That(tip.ShownAction, Is.EqualTo(0x14));

        // 0x4e39 UIPopUpMenu (uiservice.cpp:882, uipartydialog.cpp:1822)
        var popup = new PopupMenuController { SelfCharacterId = 1 };
        var popupHost = Load(popup, Model());
        popup.OpenForPartySlot(100, 100, 1, new PlayerState { Name = "Hero", Level = 10, HpCur = 100 });
        Assert.That(popup.IsClosed, Is.False);

        FieldHudUnload.Unload(new FieldHudUnload.Overlays
        {
            KillCount = kill,
            ActionTooltip = tip,
            PopupMenu = popup,
        });

        Assert.That(kill.Shown, Is.Zero, "0x4e51 UIKillCount hides and resets m_nShown on field unload");
        Assert.That(tip.ShownAction, Is.EqualTo(-1), "0x4e5c UIActionTooltip hides on field unload");
        Assert.That(popup.IsClosed, Is.True, "0x4e39 UIPopUpMenu closes on field unload");
        Assert.That(killHost.RT.Errors, Is.Empty);
        Assert.That(tipHost.RT.Errors, Is.Empty);
        Assert.That(popupHost.RT.Errors, Is.Empty);
    }

    [Test, GameData]
    public void FieldHudUnloadResetsCastingBarAndStanceBarAndGuideEvent()
    {
        // 0x4e72 UICastingBar (uiservice.cpp:884, uicameraeditdialog.cpp:925)
        long now = 1000;
        var cast = new CastingBarController { NowMs = () => now };
        var castHost = Load(cast, Model());
        var listener = new CastListenerStub();
        cast.StartCastingText(listener, "Casting", 5000, true, true, "");
        Assert.That(cast.IsCasting, Is.True);

        // 0x4e53 UIGuideEvent (uiservice.cpp:877, uiguideeventarrow.cpp:104)
        int stoppedLoop = 0;
        var guide = new GuideEventController
        {
            Strings = Ms2.Ui.Guide.GuideStrings.Shared(packs, "en"),
            PlayLoopEffect = _ => 42,
            StopLoopEffect = id => stoppedLoop = id,
        };
        var guideHost = Load(guide, Model());
        guide.QueueOrShowTextTip(1, 1);
        guide.QueueOrShowTextTip(2, 2);
        Assert.That(guide.IsTextTipShowing, Is.True);

        // 0x4f9a UIStanceBar (uiservice.cpp:898, unit_140ba2180_uistancesbar.cpp:42) — KMS only (GMS2 ships no movie)
        StanceBarController stance = null;
        UiHost stanceHost = null;
        if (src.Movie("uistancebar") != null)
        {
            stance = new StanceBarController();
            stanceHost = Load(stance, Model());
            stance.StartStance(20000, 30000);
            stance.UpdateStep(3);
            for (int i = 0; i < 5; i++) stanceHost.Player.Tick();
            Assert.That(((AsMovieClip)stanceHost.Entity).visible, Is.True);
            Assert.That(stance.Step, Is.EqualTo(3));
        }

        FieldHudUnload.Unload(new FieldHudUnload.Overlays
        {
            CastingBar = cast,
            GuideEvent = guide,
            StanceBar = stance,
        });

        Assert.That(cast.IsCasting, Is.False, "0x4e72 UICastingBar stops active cast on field unload");
        Assert.That(cast.Listener, Is.Null, "0x4e72 UICastingBar drops listener on field unload");
        Assert.That(listener.Cancelled, Is.Zero, "UICastingBar::vfunc_3 drops listener without calling OnCastingCancelled");
        Assert.That(guide.IsTextTipShowing, Is.False, "0x4e53 UIGuideEvent clears tips on field unload");
        Assert.That(castHost.RT.Errors, Is.Empty);
        Assert.That(guideHost.RT.Errors, Is.Empty);
        if (stance != null)
        {
            Assert.That((stance.Stopped, stance.Step), Is.EqualTo((false, 1)),
                "0x4f9a UIStanceBar resets m_84 and m_80 to post-reload state");
            Assert.That(((AsMovieClip)stanceHost.Entity).currentLabel, Is.EqualTo("hide"),
                "0x4f9a UIStanceBar hides running movie on field unload");
            Assert.That(stanceHost.RT.Errors, Is.Empty);
        }
    }

    [Test, GameData]
    public void FieldHudUnloadClearsRewardNotifyAndSidePopupAndFameNotifyAndGuildFlagAndHouseMark()
    {
        // 0x4e5d UIRewardNotify (uiservice.cpp:883, uirewardnotify.cpp:174)
        int rewardUnloads = 0;
        var reward = new RewardNotifyController { Block = true, UnloadMovie = () => rewardUnloads++ };
        var rewardHost = Load(reward, Model());
        reward.ShowMeratNotice(100);
        Assert.That(reward.Pending, Is.EqualTo(1));

        // 0x4f57 UISidePopupTalk (uiservice.cpp:890, uisidepopuptalk_1.cpp:189)
        int sideUnloads = 0;
        bool? minimapShown = null;
        var side = new SidePopupTalkController
        {
            UnloadRequested = () => sideUnloads++,
            MinimapAndQuestGuideVisible = v => minimapShown = v,
        };
        side.ShowPopup(new SidePopupTalkParam(1, "Npc", "", 1000, "", "", "Hello"));

        // 0x4f5a UIFameContentsNotify (uiservice.cpp:891, uirewardnotify.cpp:710)
        int fameUnloads = 0;
        UiHost fameHost = null;
        var fame = new FameContentsNotifyController
        {
            QuestAlliance = _ => 1,
            Fame = new FameTexts { Table = tables.Fame, CommonByKey = tables.Common },
            UnloadMovie = () => fameUnloads++,
        };
        fame.LoadMovie = () => fameHost = Load(fame, Model());
        fame.QueueOpening(1);
        Assert.That(fameHost, Is.Not.Null);
        Assert.That(fameUnloads, Is.Zero);

        // 0x4ea8 UIGuildFlagTooltip (uiservice.cpp:881, uiguildflagtooltip.cpp:76)
        int flagUnloads = 0;
        var flag = new GuildFlagTooltipController();
        flag.UnloadRequested += () => flagUnloads++;

        // 0x4e88 UIHouseMark (uiservice.cpp:897, uihousemark.cpp:607)
        var house = new HouseMarkController();
        var houseHost = Load(house, Model());
        house.Add(1, new Vec3(0, 0, 0), true);
        Assert.That(house.FindPosition(1), Is.Not.Null);

        // 0x4f73 UILapenshardShieldBar (uiservice.cpp:896, uilapenshardsystemdialog.cpp:969)
        var shield = new LapenshardRecorder { IsLoaded = true };

        FieldHudUnload.Unload(new FieldHudUnload.Overlays
        {
            RewardNotify = reward,
            SidePopup = side,
            FameNotify = fame,
            GuildFlagTooltip = flag,
            HouseMark = house,
            LapenshardBar = shield,
        });

        Assert.That((reward.Pending, reward.Block, rewardUnloads), Is.EqualTo((0, false, 1)),
            "0x4e5d UIRewardNotify clears queue and unloads on field unload");
        Assert.That((sideUnloads, minimapShown), Is.EqualTo((1, true)),
            "0x4f57 UISidePopupTalk unloads and restores minimap/quest guide on field unload");
        Assert.That(fameUnloads, Is.EqualTo(1), "0x4f5a UIFameContentsNotify unloads movie on field unload");
        Assert.That(fame.Pending.Count(), Is.EqualTo(1), "0x4f5a keeps queued banners for next field fade-in");
        Assert.That(flagUnloads, Is.EqualTo(1), "0x4ea8 UIGuildFlagTooltip unloads on field unload");
        Assert.That(house.FindPosition(1), Is.Null, "0x4e88 UIHouseMark clears marks on field unload");
        Assert.That(shield.Calls, Is.EqualTo(new[] { "hide" }), "0x4f73 UILapenshardShieldBar hides on field unload");
        Assert.That(rewardHost.RT.Errors, Is.Empty);
        Assert.That(fameHost.RT.Errors, Is.Empty);
        Assert.That(houseHost.RT.Errors, Is.Empty);
    }

    [Test]
    public void FieldHudUnloadHidesAndUnloadsMicrogameOverlays()
    {
        int rpsUnloads = 0, danceUnloads = 0, msgUnloads = 0;
        var rps = new MicroGameRpsController { UnloadMovie = () => rpsUnloads++ };
        rps.PopUp();
        var dance = new MicroGameCoupleDanceController { UnloadMovie = () => danceUnloads++ };
        dance.Show(1, 5);   // arcade mode (Mode != 0)
        var msg = new MicroGameCoupleDanceMessageController { UnloadMovie = () => msgUnloads++ };
        msg.ShowMessage("Stage 1", 3f);

        Assert.That((rps.Shown, dance.Shown, msg.Last.HasValue), Is.EqualTo((true, true, true)));

        FieldHudUnload.Unload(new FieldHudUnload.Overlays
        {
            MicroRps = rps,
            MicroDance = dance,
            MicroDanceMessage = msg,
        });

        Assert.That((rps.Shown, rpsUnloads), Is.EqualTo((false, 1)), "0x4f60 UIMicroGameRps hides and unloads");
        Assert.That((dance.Shown, danceUnloads), Is.EqualTo((false, 1)), "0x4f70 UIMicroGameCoupleDance hides and unloads");
        Assert.That((msg.Last.HasValue, msgUnloads), Is.EqualTo((false, 1)), "0x4f72 UIMicroGameCoupleDanceMessage unloads");
    }
}
