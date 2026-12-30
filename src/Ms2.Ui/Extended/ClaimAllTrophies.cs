using Ms2.Net.Extended;
using Ms2.Ui.Hud;

namespace Ms2.Ui.Extended;

/// <summary>
/// The trophy window's button that takes every waiting reward at once, on an extended server. It fills <see cref="AchieveController.Many"/>
/// while the feature is on; a press asks <see cref="TrophyClaimAll"/> for at most <see cref="TrophyClaimAll.Most"/> trophies, those of kind
/// <see cref="LeftOut"/> left out, and the server takes one such send at most every <see cref="TrophyClaimAll.GapMs"/> ms, so a press inside
/// that gap sends nothing. The answers are the stock trophy updates, which end each trophy's wait.
/// </summary>
public sealed class ClaimAllTrophies
{
    /// <summary>The trophy kind whose rewards the button leaves out.</summary>
    public const int LeftOut = 8;
    public const string Text = "$s_ms2godot_achieve_claim_all";

    readonly AchieveController achieve;
    readonly ExtendedFeatures features;
    long last;
    bool sent;
    public Func<long> Now = static () => Environment.TickCount64;

    ClaimAllTrophies(AchieveController achieve, ExtendedFeatures features) => (this.achieve, this.features) = (achieve, features);

    /// <summary>Gives the trophy window its button, once for the window's life so that the gap outlasts a close. It is there while the
    /// server has the feature: the connection can change between two opens, and under an open window.</summary>
    public static ClaimAllTrophies Attach(AchieveController achieve, ExtendedFeatures features)
    {
        var button = new ClaimAllTrophies(achieve, features);
        achieve.Many = new AchieveMany { Text = Text, Shown = () => features.On(ExtendedFeature.ClaimAll), Ready = button.Ready, Press = () => button.Press() };
        return button;
    }

    /// <summary>Something waits that no request is out for. The gap is not asked: nothing draws the window again when it ends.</summary>
    public bool Ready() => features.On(ExtendedFeature.ClaimAll) && achieve.AnyRewardWaiting(LeftOut);

    /// <summary>Asks for the waiting rewards; false when nothing went out.</summary>
    public bool Press()
    {
        if (!features.On(ExtendedFeature.ClaimAll)) return false;
        long now = Now();
        if (sent && now - last < TrophyClaimAll.GapMs) return false;
        int[] ids = achieve.RewardsWaiting(LeftOut, TrophyClaimAll.Most);
        if (ids.Length == 0 || !achieve.TakeMany(ids, new TrophyClaimAll(ids))) return false;
        (sent, last) = (true, now);
        return true;
    }
}
