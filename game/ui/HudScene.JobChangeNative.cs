using Ms2.Ui.Hud;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>The preview of a job as the engine draws it, beside the talk it belongs to; on phones a page over it.</summary>
public partial class HudScene
{
    ProgressLook jobChangeLook;

    ProgressLook JobChangeLook() => jobChangeLook ??= new(JobChangeCanvas.Movie, JobChangeCanvas.Ask)
    {
        Shown = () => JobChangeOpen ? jobChangeMovie : null, IsNative = () => jobChange?.Native != null,
        Again = () => jobChangeMovie = OtherForm(jobChangeMovie, NewJobChangeView),
    };

    MovieDialog NewJobChangeView()
    {
        var c = jobChange;
        c.Native = null;
        _ = ProgressLooks;
        var m = NewProgressView(JobChangeLook(), c, PhoneJobChangeWindow.LayoutWidth,
            () =>
            {
                var h = new JobChangeWindowHost(c);
                return (h, (art, image, missing) => new JobChangeCanvas(h, assets, art, image, missing));
            },
            kit =>
            {
                var page = new PhoneJobChangeWindow(kit);
                c.Native = page.View;
                return (new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; }), page);
            });
        // setVideo(true, job): the movie's own video player draws nothing by itself
        if (c.Native == null) m.AddChild(new MovieVideo(m, assets.Packs, () => m.Host.Child("m_video") is Ms2.Avm2.Flash.AsContainer video ? video.getChildByName("videoPlayer") : null));
        return m;
    }
}
