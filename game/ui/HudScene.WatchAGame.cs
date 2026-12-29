using System;
using System.Collections.Generic;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// The hide and seek spectator box 0x4f91 (UIWatchAGameDialog), opened and closed by HideAndSeek mode 7 for the own PC
/// (CSceneStateGame::OnHideAndSeek, scenestategame.cpp:5318-5340): show sets the value, the character and the flag on the
/// dialog object, then OpenDialog; else CloseDialog. The client keeps the dialog object after its close, so the controller is
/// made once and its movie loaded per open.
/// </summary>
public partial class HudScene
{
    WatchAGameDialogController watchAGame;
    MovieDialog watchAGameMovie;
    Action unwatchHideAndSeek;
    bool hideAndSeekHudActive;
    HideAndSeekResultDialogController hideAndSeekResult;
    MovieDialog hideAndSeekResultMovie;

    /// <summary>The hide and seek result window while it is open, for checks.</summary>
    public HideAndSeekResultDialogController HideAndSeekResultDialog =>
        hideAndSeekResult is { IsClosed: false } && hideAndSeekResultMovie != null ? hideAndSeekResult : null;

    /// <summary>The spectator box while it is open, for checks.</summary>
    public WatchAGameDialogController WatchAGameDialog => watchAGame is { IsClosed: false } && watchAGameMovie != null ? watchAGame : null;

    void WatchHideAndSeek()
    {
        UnwatchHideAndSeek();
        if (Net.LiveSession.Instance is not { } live) return;
        Action<HideAndSeekWatch> onWatch = w => OnWatchAGame(live, w);
        live.HideAndSeekWatchReceived += onWatch;
        Action<HideAndSeekResult> onResult = r => OnHideAndSeekResult(live, r);
        live.HideAndSeekResultReceived += onResult;
        // mode 2 for the own PC (scenestategame.cpp:5237-5272): seeker (type 2) enables hide-and-seek slot mode and places
        // 0x4efc at (0x122, -50); other types hide main player info (reason 2) and place 0x4efc at (0, -50); then FUN_141add0b0(0x4e3d)
        Action<HideAndSeekLifeBar> onLifeBar = OnHideAndSeekLifeBar;
        live.HideAndSeekLifeBarReceived += onLifeBar;
        // mode 4 for the own PC (scenestategame.cpp:5289-5300): UIArcadeLifeBar::SetLife
        Action<HideAndSeekLife> onLife = l => EnsureArcadeLife().SetLife(l.Life, l.Max);
        live.HideAndSeekLifeReceived += onLife;
        // mode 3 for the own PC (scenestategame.cpp:5274-5287): SetHideAndSeekSlotMode(false), SetHideReason(2, true), CloseDialog(0x4efc)
        Action<HideAndSeekEnd> onEnd = _ => RestoreHideAndSeekHud(fromEndPacket: true);
        live.HideAndSeekEndReceived += onEnd;
        unwatchHideAndSeek = () =>
        {
            live.HideAndSeekWatchReceived -= onWatch;
            live.HideAndSeekResultReceived -= onResult;
            live.HideAndSeekLifeBarReceived -= onLifeBar;
            live.HideAndSeekLifeReceived -= onLife;
            live.HideAndSeekEndReceived -= onEnd;
            RestoreHideAndSeekHud();
            if (hideAndSeekResultMovie != null) { hideAndSeekResultMovie.Host.Unload(); hideAndSeekResultMovie.QueueFree(); }
            hideAndSeekResultMovie = null;
            hideAndSeekResult = null;
            if (watchAGameMovie != null) { watchAGameMovie.Host.Unload(); watchAGameMovie.QueueFree(); }
            watchAGameMovie = null;
            watchAGame = null;
        };
    }

    void OnHideAndSeekLifeBar(HideAndSeekLifeBar b)
    {
        hideAndSeekHudActive = true;
        var bar = EnsureArcadeLife();
        if (b.Type == 2)
        {
            playerInfo?.SetHideAndSeekSlotMode(true);
            bar.SetPosition(0x122, -50);
        }
        else
        {
            playerInfo?.SetHideReason(MainPlayerInfoController.ArcadeHideReason, false);
            bar.SetPosition(0, -50);
        }
        bar.Start(b.Init, b.Life, b.Max);
        UpperHpBarLoaded(false);   // CUIService::FUN_141add0b0(0x4e3d), scenestategame.cpp:5271
    }

    void RestoreHideAndSeekHud(bool fromEndPacket = false)
    {
        if (fromEndPacket || hideAndSeekHudActive)
        {
            hideAndSeekHudActive = false;
            playerInfo?.SetHideAndSeekSlotMode(false);
            playerInfo?.SetHideReason(MainPlayerInfoController.ArcadeHideReason, true);
            UpperHpBarLoaded(true);
        }
        if (arcadeLife is { IsClosed: false } && arcadeLifeMovie != null) arcadeLife.Close();
        (field ?? FindField(this))?.RestoreHiddenEntities();
    }

    void UnwatchHideAndSeek()
    {
        unwatchHideAndSeek?.Invoke();
        unwatchHideAndSeek = null;
    }

    WatchAGameDialogController EnsureWatchAGame(Net.LiveSession live)
    {
        if (watchAGame != null) return watchAGame;
        var c = new WatchAGameDialogController
        {
            Gms2 = live.GameProfile.IsGms2,
            CameraObjects = () => (IReadOnlyList<int>)(field ?? FindField(this))?.Triggers?.CameraObjectIds() ?? Array.Empty<int>(),
            QueueCameraStep = (id, start) => (field ?? FindField(this))?.Triggers?.QueueCameraStep(id, start),
            OwnPc = () => player is { } me && live.OwnFieldCharacterId != null
                ? new WatchAGameDialogController.EmotionState
                {
                    OnWater = me.OnWater, StateId = me.ClientStateId, HideAndSeekFlag = live.OwnHideAndSeek?.Caught == true,
                }
                : null,
            Emotion = id => PlayOwnEmotionState(id),
        };
        c.Unloaded += () => { watchAGameMovie?.Host.Unload(); watchAGameMovie?.QueueFree(); watchAGameMovie = null; };
        return watchAGame = c;
    }

    /// <summary>PCBase::FUN_14166ed70 (pcbase.cpp:3674): the skill row; in state 0xb with the row's anim already running nothing,
    /// else StateEmotion with it (no packet: the state is entered locally).</summary>
    void PlayOwnEmotionState(int id)
    {
        if (player is not { } me || hudModel.Tables?.Skills.GetSkillData((uint)id) is not { } row) return;
        if (me.ClientStateId == 0xb && me.EmotionAnim == row.ParamStr) return;
        me.EnterEmotion(row);
    }

    /// <summary>HideAndSeek mode 7 for the own PC.</summary>
    void OnWatchAGame(Net.LiveSession live, HideAndSeekWatch w)
    {
        var c = EnsureWatchAGame(live);
        if (!w.Show)
        {
            if (WatchAGameDialog != null) c.Close();
            return;
        }
        c.SetValue(w.Value);
        c.SetCharId(w.ObjectId);
        if (!c.Gms2) c.SetFlag(w.Flag);   // the global scene sets no flag (scenestategame.cpp:5931-5934)
        if (Net.LiveSession.LiveCheck) GD.Print($"live: watch a game open value {w.Value} flag {w.Flag}");
        if (WatchAGameDialog != null) return;
        if (GuideRefusesOpen(c.TypeName)) return;
        if (watchAGameMovie != null) { watchAGameMovie.Host.Unload(); watchAGameMovie.QueueFree(); watchAGameMovie = null; }
        watchAGameMovie = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        uiRoot.AddChild(watchAGameMovie);
    }

    /// <summary>HideAndSeek mode 8 for the own PC (scenestategame.cpp:5349-5365): SetResult on the dialog, then OpenDialog 0x4f92.
    /// The dialog object outlives its movie, so one controller serves every open.</summary>
    void OnHideAndSeekResult(Net.LiveSession live, HideAndSeekResult r)
    {
        var c = hideAndSeekResult ??= NewHideAndSeekResult(live);
        c.SetResult(r.Round, r.ItemId, r.Unused, r.Count);
        if (Net.LiveSession.LiveCheck) GD.Print($"live: hide and seek result open round {r.Round} item {r.ItemId} count {r.Count}");
        if (HideAndSeekResultDialog != null) return;
        if (GuideRefusesOpen(c.TypeName)) return;
        if (hideAndSeekResultMovie != null) { hideAndSeekResultMovie.Host.Unload(); hideAndSeekResultMovie.QueueFree(); hideAndSeekResultMovie = null; }
        hideAndSeekResultMovie = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        uiRoot.AddChild(hideAndSeekResultMovie);
    }

    HideAndSeekResultDialogController NewHideAndSeekResult(Net.LiveSession live)
    {
        var c = new HideAndSeekResultDialogController
        {
            Rows = () => live.HideAndSeekResultRows(),
            Sound = key => FieldAudio.Instance?.PlayUi(key),
        };
        c.Unloaded += () => { hideAndSeekResultMovie?.Host.Unload(); hideAndSeekResultMovie?.QueueFree(); hideAndSeekResultMovie = null; };
        return c;
    }
}
