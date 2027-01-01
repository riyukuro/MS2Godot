using System;
using System.Collections.Generic;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The box of a talk's gamble drawn natively: the picture of <see cref="GambleWindow"/>.</summary>
public sealed partial class GambleCanvas : PlacedCanvas
{
    public const string Movie = GambleArt.Movie;
    static readonly StringName NodeName = "GambleCanvas";

    readonly GambleView view;
    readonly GambleArt film;
    internal GambleArt Film => film;
    readonly BagSlotLook look = new();
    readonly List<(string Name, object Value)> members = new();
    int drawn = -1;

    public GambleCanvas(GambleWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        view = host.Window.View;
        film = new GambleArt(this, pics, view);
        Name = NodeName;
    }

    public static void Ask(NativePictures p) => GambleArt.Ask(p);

    protected override bool HasLight => false;

    protected override void Make()
    {
        base.Make();
        film.Make(NewLayer(), new Vector2(0, (float)GambleWindow.OriginY));
        for (int i = 0; i < GambleArt.Slots; i++) DrawSlot(i);
        drawn = view.Film.Ran;
    }

    protected override bool Moves => base.Moves || drawn != view.Film.Ran;
    protected override void Move(double delta)
    {
        base.Move(delta);
        if (drawn == view.Film.Ran) return;
        drawn = view.Film.Ran;
        film.Step();
    }

    protected override void DrawGround(DrawLayer back, DrawLayer front) { }
    protected override Face? FaceOf(in Place p) => null;

    protected override void FillMore(PlacedMarks marks)
    {
        base.FillMore(marks);
        if ((marks & PlacedMarks.Content) == 0) return;
        for (int i = 0; i < GambleArt.Slots; i++) DrawSlot(i);
        film.DrawResult();
        film.Step();
    }

    // the slots move with the film, so they are drawn in it and not in the window's places
    protected override BagSlotLook ShownLook(int shown)
    {
        members.Clear();
        look.Read(shown < view.Results.Count && view.Results[shown].Slot is { } slot && view.Members(slot, members) ? members : null);
        return look;
    }

    protected override void DrawSlot(int shown)
    {
        if (film.Slot(shown) is { } slot) DrawSlotLook(slot, shown, ShownLook(shown), false);
    }
}
