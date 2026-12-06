using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// The interior preview (UIInteriorPreviewDialog, 0x4ee3, <see cref="InteriorPreviewDialogController"/>): the shop's and the
/// merat market's onClickPreview on a UGCMapPackage item (GetInteriorPreviewDialog(0x4ee3), one dialog kept for the session).
/// </summary>
public partial class HudScene
{
    InteriorPreviewDialogController interiorPreview;
    MovieDialog interiorPreviewMovie;

    /// <summary>The open dialog, else a new one whose first preview asks the open (the closed dialog's vfunc_67 cleared its
    /// item and place, so a fresh controller stands for it).</summary>
    InteriorPreviewDialogController InteriorPreview()
    {
        if (interiorPreview is { IsClosed: false } && interiorPreviewMovie != null) return interiorPreview;
        FreeMovie(ref interiorPreviewMovie);       // a closing one still in its tween
        ugcPackages ??= new Ms2.Formats.World.UgcMapPackages(assets.Packs);
        var t = hudModel.Tables;
        var c = interiorPreview = new InteriorPreviewDialogController
        {
            Tables = t,
            Package = ugcPackages.Get,
            Common = id => t.Common(id) ?? "",
        };
        // OpenDialog(0x4ee3)
        c.OpenAsked += () => MountMini(c, () => interiorPreviewMovie, m => interiorPreviewMovie = m);
        return c;
    }

    /// <summary>UIShopDialog onClickPreview (uishopdialog.cpp:1164-1166): FUN_140f4ce70(item, x, y).</summary>
    void OpenInteriorPreviewAt(int itemId, float x, float y) => InteriorPreview().PreviewAt(itemId, x, y);

    /// <summary>UIMeratMarketDialog::OnClickPreview (uimeratmarketdialog.cpp:4038-4039): FUN_140f4cd90(item).</summary>
    void OpenInteriorPreview(int itemId) => InteriorPreview().Preview(itemId);
}
