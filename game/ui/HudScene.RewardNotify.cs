using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// UIRewardNotify (0x4e5d, movie uirewardnotify) with its C++ side as <see cref="RewardNotifyController"/>: the merat toasts
/// the Meret packets post. The movie loads on the first toast and stays; the controller holds toasts back until it is
/// loaded (UIRewardNotify::AppendReward) and hands them over from the frame step (vfunc_15).
/// </summary>
public partial class HudScene
{
    MovieDialog rewardNotifyMovie;
    RewardNotifyController rewardNotify;
    bool skillBookOpen;                 // the skill book is open: handed to the reward notify when it is created


    RewardNotifyController EnsureRewardNotify()
    {
        if (rewardNotify != null) return rewardNotify;
        var c = rewardNotify = new RewardNotifyController
        {
            Sound = key => FieldAudio.Instance?.PlayUi(key),
            SubSceneId = () => Ms2Godot.Net.LiveSession.Instance?.Guide?.World.SubSceneId ?? 0,
            UnloadMovie = UnloadRewardNotify,
        };
        c.NotifySkillBookDialog(skillBookOpen);        // kept by the controller, sent when its movie loads
        c.OpenDialog += id => GD.Print($"reward notify: dialog 0x{id:x} is not in this HUD");
        rewardNotifyMovie = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        uiRoot.AddChild(rewardNotifyMovie);
        return c;
    }

    /// <summary>UIRewardNotify::vfunc_3 (@0x141abe2d0, uirewardnotify.cpp:174): unload the movie on field leave; EnsureRewardNotify reloads on next toast.</summary>
    void UnloadRewardNotify()
    {
        rewardNotify = null;
        if (rewardNotifyMovie == null) return;
        var m = rewardNotifyMovie;
        rewardNotifyMovie = null;
        if (!IsInstanceValid(m)) return;
        m.Host.Unload();
        m.GetParent()?.RemoveChild(m);
        m.QueueFree();
    }
}
