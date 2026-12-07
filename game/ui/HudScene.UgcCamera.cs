using System;
using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// The UGC camera (UIUGCCameraDialog 0x4e5b, <see cref="UgcCameraDialogController"/>): key row 400008 and the game menu's
/// OnCamera toggle it (CUIService::ToggleDialog). Its snapshot is the viewport's rect saved under the UGC image folder
/// (SaveUgcThumbnailImage), which the image upload dialog lists.
/// </summary>
public partial class HudScene
{
    UgcCameraDialogController ugcCamera;
    MovieDialog ugcCameraMovie;

    bool UgcCameraOpen => ugcCameraMovie != null && ugcCamera?.IsClosed == false;

    /// <summary>ToggleDialog(0x4e5b).</summary>
    void ToggleUgcCamera()
    {
        if (UgcCameraOpen) { ugcCamera.Close(); return; }
        if (GuideRefusesOpen("UGCCameraDialog")) return;
        if (ugcCameraMovie != null)
        {
            ugcCameraMovie.Host.Unload();
            ugcCameraMovie.QueueFree();
            ugcCameraMovie = null;
        }
        var k = Ms2.Ui.FeatureElements.Constants(assets.Packs);
        var c = ugcCamera = new UgcCameraDialogController
        {
            DefaultSize = k.Int("UGCCameraDefaultSize", 320),
            MinSize = k.Int("UGCCameraMinSize", 160),
            MaxSize = k.Int("UGCCameraMaxSize", 640),
            PreviewTime = k.Int("UGCCameraSnapshotPreviewTime", 3000),
            // the movies draw at u (window pixels per stage pixel): the stage rect divided by 1/u is the viewport's
            UiScale = () => u > 0 ? 1f / u : 1f,
            SaveThumbnail = (l, t, r, b) => Ugc().SaveUgcThumbnailImage(l, t, r, b).Name,
            PlaySound = UiSound.PlayName,
            RefreshUpload = () => { if (uploadDialog is { IsClosed: false }) uploadDialog.Rebuild(); },
            OpenProfileUpload = () => Ugc().OpenProfileUpload(),
        };
        var m = ugcCameraMovie = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        c.Unloaded += () =>
        {
            m.Host.Unload();
            m.QueueFree();
            if (ugcCameraMovie == m) ugcCameraMovie = null;
        };
        uiRoot.AddChild(m);
    }

    /// <summary>SaveBufferToFileW(path, D3DXIFF_PNG, 0, rect, 0): the viewport's left, top, right, bottom (clipped to it) as a PNG
    /// at the client path's user:// file; false for an empty rect or a failed write.</summary>
    bool SaveBackBuffer(string path, int left, int top, int right, int bottom)
    {
        using var img = GetViewport().GetTexture().GetImage();   // disposed on every return, the empty rect's included
        if (img == null) return false;
        int l = Math.Clamp(left, 0, img.GetWidth()), t = Math.Clamp(top, 0, img.GetHeight());
        int r = Math.Clamp(right, 0, img.GetWidth()), b = Math.Clamp(bottom, 0, img.GetHeight());
        if (r <= l || b <= t) return false;
        using var crop = img.GetRegion(new Rect2I(l, t, r - l, b - t));
        string file = Net.UgcFileService.GlobalUnderRoot(path);
        if (file.Length == 0) return false;   // not a Custom path, or one that leaves the folder
        try { System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)); }
        catch (Exception e) { GD.PushWarning("ugc camera: " + e.Message); return false; }
        return crop.SavePng(file) == Error.Ok;
    }
}
