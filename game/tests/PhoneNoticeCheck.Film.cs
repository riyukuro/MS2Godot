using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary><c>--part film</c>: a cut scene film over the HUD, on a phone and with <c>--form pc</c>. The prompt is inside the safe area and
/// large enough, the option "Original windows" changes the form while the film runs and it goes on at the same moment, a press on the
/// prompt asks and its yes sends one request, and nothing is left of the film once it is over.</summary>
public partial class PhoneNoticeDriver
{
    const string AskedFilm = "DestinyofMika.swf";

    async Task Film(bool phone)
    {
        bool was = Settings.OriginalInventory;
        if (was) Choose(false);
        await Until(() => Call<NativeWindowArt>("CutSceneFilmPaneArt") != null);
        int asked = 0;
        MovieLayerHost.Layers.EnterCutScene();
        var film = hud.OfflineCutSceneMovie = new CutSceneMovie(_ => asked++) { Layers = MovieLayerHost.Layers };
        film.Start(AskedFilm, 1);
        await Until(() => hud.CutSceneSwfFrame() >= 0);
        MovieDialog Dialog() => Field<MovieDialog>("cutSceneSwfMovie");
        var pane = Field<CutSceneMovieController>("cutSceneSwfPane");
        Check(pane?.Native != null, "the engine draws the film");
        if (pane?.Native is not { } part) return;
        await Seconds(1.5);
        await Shot("film");
        var canvas = Find<CutSceneFilmCanvas>(Dialog().View);
        var to = canvas.GetGlobalTransformWithCanvas();
        var window = new Rect2(Vector2.Zero, Wanted);
        var metrics = PhoneUi.MetricsFor(hud.GetWindow(), PhoneHouseWindow.LayoutWidth);
        var safe = phone ? new Rect2((float)metrics.SafeLeft, (float)metrics.SafeTop, (float)(metrics.SafeRight - metrics.SafeLeft), (float)(metrics.SafeBottom - metrics.SafeTop)) : window;
        Rect2 Seen(Ms2.Avm2.Flash.RectD r) => to * new Rect2((float)r.X, (float)r.Y, (float)r.W, (float)r.H);
        Rect2 prompt = to * canvas.PromptPlate, press = Seen(part.PromptBox), stage = Seen(new(0, 0, part.Width, part.Height));
        var (x, y, scale) = part.Place;
        var picture = Seen(new(x, y, NativeCutSceneFilm.FilmW * scale, NativeCutSceneFilm.FilmH * scale));
        double letters = canvas.PromptLetters * to.Y.Length();
        GD.Print($"phone notice film: prompt {prompt}, press {press}, letters {letters:0.0} (least {metrics.Least:0.0}), tap {metrics.Tap:0.0}, picture {picture} on {stage}");
        Check(stage.Grow(.5f).Encloses(window), $"the black ground {stage} covers the window");
        Check(safe.Grow(1.5f).Encloses(prompt), $"the prompt {prompt} is inside {safe}");
        Check(part.KeyShown == !phone, "the prompt names a key where there is one");
        if (phone)
        {
            Check(picture.Size.Y >= window.Size.Y - 1 || picture.Size.X >= window.Size.X - 1, $"the film {picture} is as large as the screen lets it");
            Check(letters >= metrics.Least - .1, $"the prompt's letters are {letters:0.0} px, at least {metrics.Least:0.0}");
            Check(press.Intersection(window).Size.Y >= metrics.Tap - 1, $"a finger has {press.Intersection(window).Size.Y:0} px of the prompt, at least {metrics.Tap:0}");
        }

        // the option changes while it runs, to and fro: neither form begins the film again
        foreach (bool original in new[] { true, false })
        {
            int before = hud.CutSceneSwfFrame();
            Choose(original);
            // up is what the pane has stepped once: the movie's own loader shows a first frame before that
            await Until(() => Field<CutSceneMovieController>("cutSceneSwfPane").SwfContentUp);
            int after = hud.CutSceneSwfFrame();
            pane = Field<CutSceneMovieController>("cutSceneSwfPane");
            Check(pane.Native == null == original, $"the {(original ? "movie" : "engine")} goes on with the film");
            Check(after >= before && after < before + 120, $"the film goes on at frame {after}, it was at {before}");
            await Seconds(.8);
            await Shot(original ? "film-movie" : "film-back");
        }

        // a press on the prompt asks, and its yes sends: beside its words too, where a finger may land
        part = pane.Native;
        if (part == null) return;
        canvas = Find<CutSceneFilmCanvas>(Dialog().View);
        prompt = to * canvas.PromptPlate;
        async Task Tap(Vector2 at)
        {
            foreach (bool down in new[] { true, false })
            {
                hud.GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at });
                hud.GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = at, GlobalPosition = at });
                await Seconds(.1);
            }
        }
        await Tap(window.GetCenter());
        Check(hud.ShownBoxScripted() == null, "a press on the film asks nothing");
        await Tap(phone ? press.Position + Vector2.One * 4 : prompt.GetCenter());
        await Until(() => hud.ShownBoxScripted() != null);
        Check(hud.ShownBoxScripted() is { } box && box.Msg == MessageBoxData.Common(0x88c) && asked == 0, "a press on the prompt asks first");
        await Seconds(.3);
        await Shot("film-asked");
        foreach (bool down in new[] { true, false }) Input.ParseInputEvent(new InputEventKey { Keycode = Key.Enter, PhysicalKeycode = Key.Enter, Pressed = down });
        await Until(() => asked > 0);
        await Seconds(.8);
        Check(asked == 1 && film.IsPlaying && part.PromptFrame == 37, $"the yes sends one request ({asked}) and the prompt leaves; the film waits for the server");

        // the server's stop: the film fades in a second
        film.StopIfCutScene(1);
        await Seconds(.5);
        Check(part.Leaving && Find<CutSceneFilmCanvas>(hud) != null, "the film leaves");
        await Shot("film-leaves");
        await Until(() => hud.CutSceneSwfPaneScripted().StartsWith("no pane"));     // a second of a picture each frame: longer on a slow card
        Check(hud.CutSceneSwfPaneScripted().StartsWith("no pane") && !hud.CutSceneSwfSoundPlaying, $"the film is over: {hud.CutSceneSwfPaneScripted()}");
        await Frames(Ms2Godot.Ui.SpreadFree.MaxFrames + 2);
        Check(Find<CutSceneFilmCanvas>(hud) == null, "nothing is left of the film");
        Check(Field<NativeWindowArt>("cutSceneFilmArt") == null, "its pictures are let go");
        MovieLayerHost.Layers.LeaveCutScene();
        hud.OfflineCutSceneMovie = null;
        await Seconds(.3);
        Check(new[] { "uiminimapdialog", "uimainplayerinfo" }.All(Shown().Contains), $"the HUD is back: {string.Join(", ", Shown())}");
        Choose(was);
    }
}
