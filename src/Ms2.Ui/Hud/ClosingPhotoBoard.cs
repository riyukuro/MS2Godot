using System;

namespace Ms2.Ui.Hud;

/// <summary>The parts of the closing photo the mouse can be on: no title, no close button, only what a card offers.</summary>
public enum ClosingPhotoSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, AddFriend }

/// <summary>
/// The closing photo as the engine draws it: the members' cards over the darkened screen, each with the button that asks a stranger to be
/// friends. It closes by the server's word, its time or the Escape key (a phone's Back).
/// </summary>
public sealed class ClosingPhotoBoard : PlacedWindow
{
    static readonly PressSounds sounds = PressSounds.Of((ClosingPhotoSpot.None, "nothing"), (ClosingPhotoSpot.Body, "the photo"), (ClosingPhotoSpot.Bar, "it has no title"),
        (ClosingPhotoSpot.Close, "it has no close button"), (ClosingPhotoSpot.Up, "it has no list"), (ClosingPhotoSpot.Down, "it has no list"), (ClosingPhotoSpot.Thumb, "it has no list"),
        (ClosingPhotoSpot.Track, "it has no list"));

    public readonly ClosingPhotoView View;
    readonly double leastText, leastTap;

    /// <param name="leastText">The least size of a phone's letters in units of the stage, 0 on a PC (<see cref="ClosingPhotoLayout"/>).</param>
    /// <param name="leastTap">The least size of what a finger hits, the same.</param>
    public ClosingPhotoBoard(ClosingPhotoView view, double leastText = 0, double leastTap = 0)
    {
        View = view;
        (this.leastText, this.leastTap) = (leastText, leastTap);
        view.CentredSize = (Width, Height);
        view.Changed = () =>
        {
            if (Layout.Count != view.Cards.Length) Layout = new(view.Cards.Length, leastText, leastTap);
            Relay();
        };
        Layout = new(view.Cards.Length, leastText, leastTap);
    }

    public ClosingPhotoLayout Layout { get; private set; }

    public override double Width => ClosingPhotoLayout.Width;
    public override double Height => ClosingPhotoLayout.Height;
    public override double BarHeight => 0;
    public override PressSounds Sounds => sounds;

    protected override void Lay(PlaceList into)
    {
        var ask = Layout.Ask;
        double s = Layout.Scale;
        for (int i = 0; i < View.Cards.Length; i++)
        {
            if (!View.Cards[i].CanAsk) continue;
            var (x, y) = Layout.CardAt(i);
            into.Add((int)ClosingPhotoSpot.AddFriend, i, x + ask.X * s, y + ask.Y * s, ask.Width * s, ask.Height * s, off: View.Cards[i].Asked);
        }
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        if ((ClosingPhotoSpot)hit.Part == ClosingPhotoSpot.AddFriend) View.AddFriend(hit.Index);
    }
}

/// <summary>Puts <see cref="ClosingPhotoBoard"/> on the stage in place of the movie.</summary>
public sealed class ClosingPhotoHost : PlacedWindowHost
{
    public readonly ClosingPhotoBoard Window;

    public ClosingPhotoHost(DungeonClosingPhotoDialogController controller, double leastText = 0, double leastTap = 0)
        : this(controller, new ClosingPhotoBoard(new ClosingPhotoView(), leastText, leastTap)) { }

    ClosingPhotoHost(DungeonClosingPhotoDialogController controller, ClosingPhotoBoard window) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        controller.Native = window.View;
    }

    // the ground darkens and the cards appear by the movie's own timeline; at the end the movie goes at once
    protected override (double Open, double Close)? FadeOnly => (0, 0);
    protected override bool FadesItself => true;
}
