using Ms2.Ui.Hud;

namespace Ms2.Ui.Extended;

/// <summary>
/// The guild member list's order by when a member was last in the game, on an extended server. The member data every server sends
/// already holds that time, so nothing goes out: the order is offered in the sort menu while the feature is on, and the controller asks
/// again at each open of the window, so a connection that changes takes it away or gives it.
/// </summary>
public static class GuildLastSeenOrder
{
    public static void Attach(GuildDialogController guild, ExtendedFeatures features) => guild.SeenOrder = () => features.On(ExtendedFeature.GuildLastSeen);
}
