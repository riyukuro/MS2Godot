using Ms2.Ui;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>Movie calls the client's dialog drops. The closing photo's avatar views (scaleform.ms2.entity.AvatarController) raise OnAvatar*;
/// the dark stream score and individual PvP movies link the same class, MarketBasketItemRenderer (the basket calls) and AutoCompleteTextInput
/// (OnSelected) through scaleform.ms2.utils.IncludeFiles without placing any of them. Every such call reaches only the dialog's
/// vfunc_28: UIDungeonClosingPhotoDialog::vfunc_28 (@0x140e0e960, uidungeonclosingphotodialog.cpp:336) takes onAddFriend after
/// UIDialog::vfunc_28 (@0x141925a50) and never forwards to the entry's UIAvatarPC::vfunc_27; UIDarkStreamScoreDialog and
/// UIIndividualPvPDialog (and UIScoreDialog between the first and UIDialog) have no vfunc_28 (vftable slot 28 is UIDialog::vfunc_28). So none of them may be taken here.</summary>
public class DroppedAvatarCallbackTests
{
    static readonly string[] AvatarCalls =
        { "OnAvatarClickPose", "OnAvatarMouseDown", "OnAvatarMouseMove", "OnAvatarMouseUp", "OnAvatarMouseWheel", "OnAvatarSkinColor" };
    static readonly string[] BasketCalls = { "onClickBuyBasketItem", "onClickRemoveBasketItem", "onSelected" };

    static object[] Args(string name) => name switch
    {
        "OnAvatarMouseMove" => new object[] { 10, 0, 1 },
        "OnAvatarSkinColor" => new object[] { 0xffccaa, 0xffccaa },
        _ => new object[] { 1 },
    };

    static void AssertDropped(UiController c, IEnumerable<string> names)
    {
        foreach (var n in names)
        {
            Assert.That(c.OnCallbackBeforeDialog(n, Args(n)), Is.False, c.Movie + " " + n + " (before the dialog calls)");
            Assert.That(c.OnCallback(n, Args(n)), Is.False, c.Movie + " " + n);
        }
    }

    [Test]
    public void TheClosingPhotoDropsItsAvatarViewCalls() => AssertDropped(new DungeonClosingPhotoDialogController(), AvatarCalls);

    [Test]
    public void TheDarkStreamScoreDialogDropsItsAvatarAndBasketCalls() =>
        AssertDropped(new DarkStreamScoreDialogController(), AvatarCalls.Concat(BasketCalls));

    [Test]
    public void TheIndividualPvPDialogDropsItsAvatarAndBasketCalls() =>
        AssertDropped(new IndividualPvPDialogController(null), AvatarCalls.Concat(BasketCalls));
}
