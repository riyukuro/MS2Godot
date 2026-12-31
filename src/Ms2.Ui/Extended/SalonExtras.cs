using Ms2.Ui.Hud;

namespace Ms2.Ui.Extended;

/// <summary>
/// The salon's extra things on an extended server. The look list can be searched by name, which the list the shop sent already allows,
/// and a box lets the figure's face rest in the fighting pose instead of the plain one. Neither sends anything. The salon asks again
/// at each use, so a connection that changes takes them away or gives them.
/// </summary>
public static class SalonExtras
{
    public static void Attach(BeautyShopDialogController salon, ExtendedFeatures features, Action<bool> face)
    {
        salon.Extras = () => features.On(ExtendedFeature.SalonExtras);
        salon.FaceBattle = face;
    }
}
