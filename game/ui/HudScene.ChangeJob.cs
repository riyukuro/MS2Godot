using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>
/// The job change window (UIChangeJobDialog 0x4f6b, <see cref="ChangeJobDialogController"/>) and the game menu's "jobchange"
/// entry, which the menu lists only while UIChangeJobDialog::CanChangeJob passes (gameeventmanagercli.cpp:964).
/// </summary>
public partial class HudScene
{
    ChangeJobDialogController changeJob;
    MovieDialog changeJobMovie;
    Ms2.Ui.Skills.ChangeJobTable changeJobs;

    /// <summary>CChangeJobTable, loaded once (feature 0xca and the rows' features).</summary>
    Ms2.Ui.Skills.ChangeJobTable ChangeJobs() => changeJobs ??= Ms2.Ui.Skills.ChangeJobTable.Load(assets.Packs, hudModel.IsFeatureEnabled, hudModel.Tables);

    /// <summary>The local player's job system (PC::GetJobSystem): the live book, else the fixture's.</summary>
    Ms2.Ui.Skills.JobSystem LocalJobs() => new Ms2.Ui.Skills.BookJobs().Of(hudModel, LocalBook());

    /// <summary><see cref="LocalJobs"/> for a question: one object as long as the book is the same, not to be changed or kept.</summary>
    Ms2.Ui.Skills.JobSystem AskJobs() => bookJobs.Of(hudModel, LocalBook());

    readonly Ms2.Ui.Skills.BookJobs bookJobs = new();

    Ms2.Net.Packets.SkillBook LocalBook() => Ms2Godot.Net.LiveSession.Instance is { } live
        ? live.SkillBook : UiFixture.NewCharacterSkillBook(hudModel.Tables.Skills.Jobs, hudModel.Player.SubJob / 10);

    /// <summary>UIChangeJobDialog::CanChangeJob @0x140bd88e0 for the local player.</summary>
    bool CanChangeJob()
    {
        var live = Ms2Godot.Net.LiveSession.Instance;
        if (live != null && live.SkillBook == null) return false;
        var jobs = AskJobs();
        return ChangeJobDialogController.CanChangeJob(ChangeJobs, hudModel.Tables.Skills.Jobs, hudModel.Tables.ChangeJobLevel,
            hudModel.HasLocalPlayer, jobs.JobGroupId, jobs.SubJob, hudModel.Player.Level, id => live?.Quests.Get(id)?.State ?? 0);
    }

    /// <summary>The menu offers the window: its two large pictures are read while the player looks at the menu, not when the window waits for them.</summary>
    bool OffersChangeJob()
    {
        if (!CanChangeJob()) return false;
        AskChangeJobPictures(AskJobs().SubJob);
        return true;
    }

    void AskChangeJobPictures(int subJob)
    {
        if (Settings.OriginalInventory || PagesFor(ChangeJobLook()) || changeJobLook.Art?.Pictures is not { } p || ChangeJobs().Get(subJob) is not { } row) return;
        Native.ChangeJobCanvas.BringJob(p, row.ChangeSubJobCode);
    }

    /// <summary>The menu's m_isEnabled functions this HUD answers (the rest answer no, see <see cref="GameMenuController.EnabledBy"/>).</summary>
    bool GameMenuEnabledBy(Ms2.Ui.Hud.GameMenuDef def) =>
        def.EnabledBy == "UIChangeJobDialog::CanChangeJob" && OffersChangeJob()
        || def.EnabledBy == "UIDailyMissionDialog::FUN_140bffff0" && DailyMissionController.CanOpen(hudModel)
        || def.EnabledBy == "UIMentoringDialog::IsAvailable" && Mentoring().IsAvailable()
        || def.EnabledBy == "UILevelUpPackageDialog::HasOpenPackageQuest" && Ms2Godot.Net.LiveSession.Instance is { } pk
           && LevelUpPackageController.HasOpenPackageQuest(pk.LevelUpPackage, QuestStateSource())
        || def.EnabledBy == "UIPaybackDialog::IsPaybackAvailable" && PaybackAvailable()
        || def.EnabledBy == "UITimeRunEventDialog::FUN_140ee3290" && TimeRunClaimable()
        || def.EnabledBy == Ms2.Ui.Extended.ExtendedMenu.EnabledBy && ExtendedHost.MenuShows(def.Id);

    /// <summary>The sub job's start quest, for the menu's FUN_14193b4a0.</summary>
    int ChangeJobStartQuest() => hudModel.HasLocalPlayer ? ChangeJobs().GetStartQuestId(AskJobs().SubJob) : 0;

    /// <summary>UIGameMenuDialog::UpdateSkillUpgradeNotify (@0x141938700, uigamemenudialog.cpp:1256-1275).</summary>
    bool CanUpgradeAnySkill()
    {
        if (!hudModel.HasLocalPlayer || Ms2Godot.Net.LiveSession.Instance is not { SkillBook: not null } live) return false;
        var t = hudModel.Tables;
        var jobs = AskJobs();
        ushort level = (ushort)hudModel.Player.Level;
        return SkillBookTreeController.HasUpgradableSkill(jobs, t.Skills, level,
            rank => live.SkillPoints.Remaining(rank, level, jobs.GetUsedPoint(rank), t.SkillPointLimitLevel1, t.SkillPointLimitLevel2),
            id => live.Quests.Get((int)id)?.State == 2);
    }

    Action unwatchChangeJob;

    /// <summary>The game menu's UIQuestEventListener slot 1 (vfunc_o178_1), skill/stat notify up hooks, and bag new-item count
    /// listener (UIItemEventListener vfunc_3/4/5, uigamemenudialog.cpp:956-976).</summary>
    void WatchChangeJob()
    {
        if (unwatchChangeJob != null || Ms2Godot.Net.LiveSession.Instance is not { } live) return;
        Action<int> onStarted = id =>
        {
            if (AbilityQuestTable().Quest(id)?.Type is 3 or 4 or 5 or 7 or 10) return;
            gameMenu?.OnQuestStarted(id);
        };
        live.Quests.Started += onStarted;
        // OnJob for the local player: the menu's FUN_141937e00 (0x4f2d count + UpdateSkillUpgradeNotify); mode 2
        // (scenestategame.cpp:7489-7497): with feature 0xca, UIChangeJobEffect when the new sub job is a job change's target
        Action<int> onJob = mode =>
        {
            if (mode >= 0)
            {
                gameMenu?.UpdateNotifyCount(0x4f2d);
                gameMenu?.UpdateSkillUpgradeNotify();
            }
            if (mode != 2 || !hudModel.IsFeatureEnabled(0xca)) return;
            int sub = AskJobs().SubJob;
            if (ChangeJobs().IsChangeTarget(sub)) AskChangeJobEffect(sub);
        };
        Action onSkillPoints = () => gameMenu?.UpdateSkillUpgradeNotify();
        Action onStatPoints = () => gameMenu?.UpdateStatPointNotify();
        Action<long> onBagNew = _ => gameMenu?.UpdateNotifyCount(0x4e2d);
        live.SkillBookChanged += onJob;
        live.SkillPointsChanged += onSkillPoints;
        live.Me.StatPoints.Changed += onStatPoints;
        live.Items.Changed += onBagNew;
        unwatchChangeJob = () =>
        {
            live.Quests.Started -= onStarted;
            live.SkillBookChanged -= onJob;
            live.SkillPointsChanged -= onSkillPoints;
            live.Me.StatPoints.Changed -= onStatPoints;
            live.Items.Changed -= onBagNew;
            if (changeJobEffectAsked.Job != 0) ChangeJobEffectArt.EndReads();
            changeJobEffectAsked = default;
        };
    }

    MovieDialog changeJobEffectMovie;
    ChangeJobEffectController changeJobEffect;
    MailPictures changeJobEffectArt;
    MailPictures ChangeJobEffectArt => changeJobEffectArt ??= new(Native.ChangeJobEffectCanvas.Movie, Native.ChangeJobEffectCanvas.Ask, eachDiffers: true);

    /// <summary>The effect that waits for its pictures: its job, 0 for none, and since when.</summary>
    (int Job, ulong Since) changeJobEffectAsked;
    /// <summary>The longest it waits, in ms; it shows then and its first frames wait instead.</summary>
    const ulong ChangeJobEffectWait = 500;

    /// <summary>The effect shows or waits for its pictures. On a phone the page of the next lesson, which the same quest opens, would cover all of it.</summary>
    bool ChangeJobEffectRuns => changeJobEffectAsked.Job != 0 || changeJobEffectMovie != null;

    /// <summary>The player's rank went up. The pages of the effect are large and go with each one that ends, so they are read again
    /// first, beside the game; the frame that first draws it would stand still for them.</summary>
    void AskChangeJobEffect(int subJob)
    {
        changeJobEffectAsked = (subJob, Time.GetTicksMsec());
        ShowAskedChangeJobEffect();
    }

    void ShowAskedChangeJobEffect()
    {
        var (job, since) = changeJobEffectAsked;
        if (job == 0 || !ChangeJobEffectArt.Read(assets) && Time.GetTicksMsec() - since < ChangeJobEffectWait) return;
        changeJobEffectAsked = default;
        ShowChangeJobEffect(job);
    }

    /// <summary>UIChangeJobEffect::vfunc_2: the movie loads (again) and plays; its onHide at the last frame hides it.</summary>
    void ShowChangeJobEffect(int subJob)
    {
        DropChangeJobEffect();
        var c = changeJobEffect = new ChangeJobEffectController { SubJob = () => subJob, TickMs = () => (uint)Time.GetTicksMsec() };
        // the movie's own onHide call is still running: the unload waits for the frame's end
        c.Hidden += () => Callable.From(() =>
        {
            if (changeJobEffect != c) return;
            DropChangeJobEffect();
            GD.Print("change job: effect hidden");
        }).CallDeferred();
        changeJobEffectMovie = NewChangeJobEffect();
        changeJobEffectFit = default;       // one that still played had its size; this one has none yet
        if (PhoneHelps && touchLayer != null)
        {
            // as large as a phone has it, it reaches the nearest buttons for a moment: they are drawn over it
            touchLayer.AddChild(changeJobEffectMovie);
            touchLayer.MoveChild(changeJobEffectMovie, 0);
        }
        else uiRoot.AddChild(changeJobEffectMovie);
        GD.Print($"change job: effect for sub job {subJob}");
    }

    void DropChangeJobEffect()
    {
        var m = changeJobEffectMovie;
        (changeJobEffectMovie, changeJobEffect) = (null, null);
        if (m == null || !IsInstanceValid(m)) return;
        m.Host.Unload();
        m.QueueFree();
    }

    MovieDialog NewChangeJobEffect()
    {
        var (c, window, art) = (changeJobEffect, ScreenMode.PixelSize(GetWindow()), ChangeJobEffectArt.Finish(assets));
        var dialog = new MovieDialog(assets, c, hudModel, window, native: art == null ? null : NativeChangeJobEffect.NewHost(c));
        if (art == null || c.Native is not { } part) return dialog;
        dialog.PlacedByOwner = true;
        dialog.View.AddNative(part.Root, () => new Native.ChangeJobEffectCanvas(part, assets, art, dialog.View.ResolveImage, what =>
        {
            ChangeJobEffectArt.Refuse(what);
            if (IsInsideTree()) ShowChangeJobEffectForm();
        }));
        return dialog;
    }

    /// <summary>The option was switched, or the pictures are missing: an effect that shows goes on in the other form.</summary>
    void ShowChangeJobEffectForm()
    {
        if (changeJobEffectMovie is not { } m || !IsInstanceValid(m)) return;
        if (ChangeJobEffectArt.Finish(assets) != null == (changeJobEffect.PartHost != null) || changeJobEffect.Native is { Frame: < 0 }) return;
        changeJobEffect.KeepEffect();
        changeJobEffectMovie = m.ReplacedBy(NewChangeJobEffect);
        changeJobEffectFit = default;
    }

    (float By, Vector2I Screen) changeJobEffectFit;
    /// <summary>The effect's motion, and its size on a phone, where its line would be too small to read.</summary>
    void TickChangeJobEffect()
    {
        ShowAskedChangeJobEffect();
        if (changeJobEffect?.Native is not { } part || changeJobEffectMovie is not { Released: false } m) { changeJobEffectFit = default; return; }
        part.Step(ViewShown(m));
        if (part.Frame < 0) return;             // that was its last frame
        ShowAsLarge(m, ref changeJobEffectFit, NativeChangeJobEffect.Letters, NativeChangeJobEffect.Down, NativeChangeJobEffect.Lowest);
    }

    /// <summary>The film of the window as a movie; null in the one drawn by the engine.</summary>
    MovieVideo changeJobVideo;

    bool ChangeJobOpen => changeJobMovie != null && changeJob?.Host?.Entity != null;

    /// <summary>CUIService::ToggleDialog(0x4f6b).</summary>
    void ToggleChangeJob()
    {
        if (ChangeJobOpen) { changeJob.Close(); return; }
        if (GuideRefusesOpen("ChangeJobDialog")) return;
        ShowChangeJob(NewChangeJob());
    }

    ChangeJobDialogController NewChangeJob()
    {
        var jobs = LocalJobs();
        var tipPlayer = SkillTooltipPlayer(jobs);
        var c = new ChangeJobDialogController
        {
            Table = ChangeJobs(),
            SubJob = () => jobs.SubJob,
            SkillData = id => hudModel.Tables.Skills.GetSkillData(id),
            SkillName = id => hudModel.Tables.SkillName(id),
            // ASTooltip(local player, 0x10, 2).FUN_1409e1c50(id, 1, 1) (unit_140bd7e10_uichangejobdialog.cpp FUN_140bd8040)
            SkillTooltip = id => { tipPlayer.Level = hudModel.Player.Level; return Ms2.Ui.Skills.SkillTooltip.Build(hudModel.Tables, tipPlayer, id, 1, 0x10, true); },
        };
        // UIChangeJobDialog::ShowJobChangeNotice (@0x140bd89d0): GetQuestData(quest), FindQuestTalk(quest, 100), then
        // BeginTalkWithoutNpc(script, the start npc m_2e8, 4, 0); no quest data or no talk 100 does nothing
        c.JobChangeNotice += quest =>
        {
            var qd = World.NpcTalk.ClientQuests(assets.Packs).Quest(quest);
            bool begun = ChangeJobDialogController.StartQuestTalk(quest, _ => qd, (q, npc) => World.NpcTalk.Current?.BeginTalkWithoutNpc(q, npc) == true);
            if (qd != null) GD.Print($"change job: start quest {quest}'s talk 100 {(begun ? "begun" : "not begun")} (npc {qd.StartNpc})");
        };
        return c;
    }

    void ShowChangeJob(ChangeJobDialogController c)
    {
        CloseChangeJobMovie();
        c.Unloaded += CloseChangeJobMovie;
        changeJob = c;
        // UIChangeJobDialog sets m_2c = 0x23 (unit_140bd7e10_uichangejobdialog.cpp:64) and UIDialog loads its movie at that
        // depth (LoadSwf(m_2c), uidialog.cpp:574): CommonDepth.GuideEvent, after the guide event (loaded at init), so the
        // guide's tip and arrows stay under the window
        ((Node)guideEventLayer ?? uiRoot).AddChild(changeJobMovie = NewChangeJobView());
        int job = c.SubJob();
        GD.Print($"change job: open for sub job {job} ({(c.Table.Get(job) is { } d ? $"to {d.ChangeSubJobCode}, {d.Skills1.Count}+{d.Skills2.Count} skills" : "no row")})");
    }

    void CloseChangeJobMovie()
    {
        changeJobVideo = null;
        if (changeJobMovie == null) return;
        var m = changeJobMovie;
        changeJobMovie = null;
        m.Host.Unload();
        m.QueueFree();
    }

    // ---- the scripted live run's hooks (MS2_LIVE_COMBAT_STEP jobchange): the menu's click and the window's button go the
    // movie's way, through OnCallback

    /// <summary>Whether the game menu's last build listed the jobchange entry (54), and CanChangeJob now.</summary>
    public string ChangeJobMenuState() => gameMenu == null ? "no menu"
        : $"listed {gameMenu.Listed.Contains(54)}, CanChangeJob {CanChangeJob()}, start quest {ChangeJobStartQuest()}";

    /// <summary>The menu's jobchange click (the movie's callback with the entry's name).</summary>
    public bool ChangeJobMenuClickScripted() => gameMenu != null && gameMenu.OnCallback("jobchange", System.Array.Empty<object>());

    /// <summary>The window: open, its sub job and the job name it shows; null when closed.</summary>
    public string ChangeJobWindowState()
    {
        if (!ChangeJobOpen || changeJob.IsClosed) return null;
        if (changeJob.Native is { } own)
            return $"sub job {changeJob.JobCode}, name \"{own.Name}\", video {(changeJobMovie.View?.Native switch { ChangeJobCanvas c => c.Film, PhonePageCanvas p => p.Film, _ => null } is { Playing: true } film ? film.MovieName : "none")}";
        var h = changeJob.Host;
        string name = h.Child("m_content") is { } content && h.Get(h.Get(content, "m_jobName"), "textField") is { } tf
            ? Ms2.Avm2.Rt.ToString(h.Get(tf, "text")) : "?";
        var video = changeJobVideo?.Player;
        return $"sub job {changeJob.JobCode}, name \"{name}\", video {(video is { Playing: true } ? video.MovieName : "none")}";
    }

    /// <summary>The window's change button (onChangeJob).</summary>
    public bool ChangeJobPressScripted() => ChangeJobOpen && changeJob.OnCallback("onChangeJob", System.Array.Empty<object>());

    /// <summary>Whether the job change effect's movie is up.</summary>
    public bool ChangeJobEffectUp => changeJobEffectMovie != null && GodotObject.IsInstanceValid(changeJobEffectMovie);
}
