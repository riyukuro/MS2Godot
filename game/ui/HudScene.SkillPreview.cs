using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// The skill preview window: UISkillPreviewDialog (0x4ec3, movie uiskillpreviewdialog) as <see cref="SkillPreviewController"/>,
/// opened by the dynamic action dialog's shift + right click (UIDynamicActionDialog::PreviewAction @0x14192ca10). The movie's
/// loadRenderTarget loads "img://&lt;movie&gt;:avatar/&lt;w&gt;/&lt;h&gt;"; the view is the character window's paper doll
/// (<see cref="AvatarView"/>) with the dialog's zoom (<see cref="SkillPreviewController.CameraMinDistance"/>, two steps out from the eye), and the
/// emotion plays on it (<see cref="AvatarView.PlayEmotion"/>). Escape closes it through the dialog key walk
/// (DialogGates.EscapeKey).
/// </summary>
public partial class HudScene
{
    SkillPreviewController skillPreview;   // from the first open; the dialog is the HUD's one instance (FindObject(0x4ec3))
    MovieDialog skillPreviewMovie;         // the movie, from open until the unload
    AvatarView skillPreviewView;           // the avatar's view, from the first render target load until the unload

    bool SkillPreviewOpen => skillPreviewMovie != null && skillPreview?.IsClosed == false;

    /// <summary>PreviewAction @0x14192ca10 (uidynamicactiondialog.cpp:473-481): OpenDialog(0x4ec3), then
    /// FUN_140e93e70(action, 0). An open dialog is kept (OpenDialog of an open dialog), so the next action plays on the same
    /// avatar.</summary>
    void PreviewSkillAction(uint action)
    {
        if (!SkillPreviewOpen) OpenSkillPreview();
        else skillPreview.Open();    // vfunc_65 on an open dialog: SetTopMostLayer, the kept action cleared, the avatar kept
        skillPreview?.Preview(action, 0);
    }

    void OpenSkillPreview()
    {
        var t = hudModel.Tables;
        var c = skillPreview = new SkillPreviewController
        {
            Skill = id => t.Skills.GetSkillData(id),
            HasLocalPlayer = () => GetTree().GetFirstNodeInGroup(Player.Group) is Player,
            PlayEmotion = row => skillPreviewView?.PlayEmotion(row),
            RotateLimit = avatarLimit ??= AvatarRotateLimit.FromConstants(assets.Packs),
        };
        c.Open();
        c.Unloaded += () =>
        {
            skillPreviewView?.QueueFree();
            skillPreviewView = null;
            skillPreviewMovie?.Host.Unload();
            skillPreviewMovie?.QueueFree();
            skillPreviewMovie = null;
        };
        skillPreviewMovie = NewPreviewView();
        uiRoot.AddChild(skillPreviewMovie);
    }

    /// <summary>The avatar's picture, made at the first ask at <paramref name="size"/>.</summary>
    Texture2D PreviewFigure(Vector2I size)
    {
        if (skillPreview is not { Avatar: { } avatar } c) return null;
        if (skillPreviewView == null && (skillPreviewView = AvatarView.Create(assets.Packs, Settings.NifXml, size, avatar,
                SkillPreviewController.CameraMinDistance, stepsDone: SkillPreviewController.CameraStepsDone)) != null)
        {
            AddChild(skillPreviewView);
            c.AvatarReady();      // the first draw replays the kept action
        }
        return skillPreviewView?.Image;
    }

    ProgressLook skillPreviewLook;
    ProgressLook SkillPreviewLook() => skillPreviewLook ??= new(Native.SkillPreviewCanvas.Movie, Native.SkillPreviewCanvas.Ask)
    {
        Shown = () => SkillPreviewOpen ? skillPreviewMovie : null,
        IsNative = () => skillPreview?.Native != null,
        Again = () => skillPreviewMovie = skillPreviewMovie.ReplacedBy(NewPreviewView),
    };

    MovieDialog NewPreviewView()
    {
        var c = skillPreview;
        var view = new SkillPreviewView();
        MovieDialog m = null;
        // as many pixels as the picture takes on the screen
        Texture2D Figure()
        {
            double by = (m?.View?.Native as Native.PhonePageCanvas)?.Page is PhoneSkillPreviewWindow page ? (double)page.Picture.H / SkillPreviewView.FigureHigh : m?.View?.GetGlobalTransformWithCanvas().Scale.Y ?? 1;
            by = Math.Max(1, by);
            return PreviewFigure(new((int)Math.Round(SkillPreviewView.FigureWide * by), (int)Math.Round(SkillPreviewView.FigureHigh * by)));
        }
        m = NewViewOf(SkillPreviewLook(), c, view, v => c.Native = v, () => c.Native, PhoneSkillPreviewWindow.LayoutWidth,
            released =>
            {
                var h = new SkillPreviewWindowHost(c, view, released);
                return (h, (art, image, missing) => new Native.SkillPreviewCanvas(h, assets, art, image, Figure, missing));
            },
            kit => new PhoneSkillPreviewWindow(kit, view));
        if (m.View == null) return m;
        if (m.View.Native is Native.PhonePageCanvas phone) phone.Figure = Figure;
        string figure = "img://" + m.Host.Id + ":avatar/";
        if (c.Native == null) m.View.ImageLookup = url => url.StartsWith(figure, StringComparison.OrdinalIgnoreCase) && AvatarView.SizeOf(url) is { } size ? PreviewFigure(size) : null;
        return m;
    }
}
