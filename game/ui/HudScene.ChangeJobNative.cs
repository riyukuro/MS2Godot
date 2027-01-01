using Ms2.Ui.Hud;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>The job advancement as the engine draws it; on phones a page.</summary>
public partial class HudScene
{
    ProgressLook changeJobLook;

    ProgressLook ChangeJobLook() => changeJobLook ??= new(ChangeJobCanvas.Movie, ChangeJobCanvas.Ask)
    {
        Shown = () => ChangeJobOpen ? changeJobMovie : null, IsNative = () => changeJob?.Native != null,
        Again = () => changeJobMovie = OtherForm(changeJobMovie, NewChangeJobView),
    };

    MovieDialog NewChangeJobView()
    {
        var c = changeJob;
        c.Native = null;
        changeJobVideo = null;
        _ = ProgressLooks;
        var m = NewProgressView(ChangeJobLook(), c, PhoneChangeJobWindow.LayoutWidth,
            () =>
            {
                var h = new ChangeJobWindowHost(c);
                return (h, (art, image, missing) => new ChangeJobCanvas(h, assets, art, image, missing));
            },
            kit =>
            {
                var page = new PhoneChangeJobWindow(kit);
                c.Native = page.View;
                return (new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; }), page);
            });
        // setData's moviepath: ChangeJobContent.setMovieAndPlay puts a VideoPlayer (m_moviePlayer) in m_movie.m_movie and
        // plays the row's preview (Common/jobChangePreview_<job>.usm), looped; the host draws its picture
        if (c.Native == null) m.AddChild(changeJobVideo = new MovieVideo(m, assets.Packs, () => m.Host.Child("m_content") is { } content ? m.Host.Get(content, "m_moviePlayer") : null));
        return m;
    }
}
