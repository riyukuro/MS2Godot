using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>The pane of a cut scene film and the prompt that leaves it. The film is one that is not shipped, so the pane stays black and
/// only the prompt is compared: the pictures of the films have a check of their own (<c>cut_scene_film</c>).</summary>
public sealed class CutSceneFilmBehaviour : BehaviourWindow
{
    const string Film = "NotShipped.swf";
    CutSceneMovie movie;
    int sends;
    Vector2 size = new(1922, 1082);

    CutSceneMovieController C => Field<CutSceneMovieController>("cutSceneSwfPane");
    public override MovieDialog Dialog => Field<MovieDialog>("cutSceneSwfMovie");
    public override bool Drawn => C?.PartHost != null;
    public override IEnumerable<object> Askers => C is { } c ? new object[] { c } : Array.Empty<object>();
    // the pane that has faded is freed by the scene, which hears of it here
    public override ICollection<string> Done => new[] { "HideComplete" };
    // the question takes no key for a moment, by the clock of the PC
    public override bool Ready => MessageBoxQueue.Layer is not { InputGuarded: true };

    public override async Task Prepare()
    {
        for (int i = 0; i < 1200 && Field<UiModel>("hudModel")?.ItemSlotSources == null; i++) await Driver.Frames(1);
        await Driver.Seconds(1);
    }

    public override void Fresh()
    {
        sends = 0;
        // an Enter without a question opens the chat, whose field would take the first key of the next play
        Hud.ReleaseChatInputsScripted();
        Hud.OfflineCutSceneMovie = movie = new CutSceneMovie(_ => sends++) { Layers = MovieLayerHost.Layers };
    }

    /// <summary>A movie that was loaded just now shows its first pictures later.</summary>
    public override async Task Settle()
    {
        Open();
        await Driver.Frames(60);
        CloseAtOnce();
        await Driver.Frames(10);
    }

    public override void Open()
    {
        movie.Start(Film, 1);
        Call("TickCutSceneMovie", 0.0);
        if (C?.Native is { } part) size = new((float)part.Width, (float)part.Height);
    }

    public override void CloseAtOnce()
    {
        if (movie.IsPlaying) movie.Stop();
        Call("FreeCutSceneSwf");
    }

    /// <summary>The prompt stands so far from the right and the lower edge of the stage, whatever its words are.</summary>
    Rect2 Prompt => new(size.X - 281, Mathf.Floor(size.Y) - 64.95f, 261, 45);
    public override Rect2 Area => new(size.X - 340, size.Y - 110, 338, 108);
    public override IEnumerable<WindowPart> Parts { get { yield return new("prompt", -1, Prompt); } }
    public override Vector2 Place(string kind, int index) => kind switch
    {
        "prompt" => Prompt.GetCenter(),
        "key" => Prompt.Position + new Vector2(30, 22),
        "film" => size / 2,
        _ => throw new ArgumentException("no part " + kind),
    };

    public override IEnumerable<(string, string)> State()
    {
        yield return ("plays", movie.IsPlaying.ToString());
        yield return ("asked the server", sends.ToString());
        yield return ("question", MessageBoxQueue.Current()?.Msg ?? "");
        yield return ("pane", (Dialog != null).ToString());
    }

    public override void Server(string what)
    {
        if (what == "stops") movie.StopIfCutScene(1);
        else base.Server(what);
    }

    public override string[] Script => new[]
    {
        "over prompt; out; click film; over key; press prompt; out; release; reopen",
        "click prompt; key Escape; out; click key; key Enter; out; key Escape; key Enter; server stops; reopen",
        "key Escape; key Escape; key Escape; key Enter; server stops; reopen; server stops; reopen; click prompt; server stops",
        // the place of a prompt that has left is still its button
        "click prompt; key Enter; click prompt; key Enter; press prompt; release; key Escape; key Enter; server stops; reopen",
    };

    public override string Wander(Random r) => Pick(r, "over prompt", "over film", "out", "click prompt", "press prompt", "release", "click film", "key Escape", "key Enter", "reopen");
}
