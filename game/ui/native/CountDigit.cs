using System;
using Godot;

namespace Ms2Godot.Ui.Native;

/// <summary>The large digit that comes up with a light, from the clip the movies share for it: of a round's number, of the seconds before a
/// start. Who draws it says which digit, and how many frames it is old.</summary>
sealed class CountDigit
{
    const string Clip = "component_v1:export_countdown_timer";
    static readonly string[] Pictures = ["m_number", "m_numberOutline"];
    static readonly NoticeFilm.Rules Rules = new() { Holes = Pictures };

    readonly NativePictures pics;
    readonly DrawLayer under;
    readonly NoticeFilm film;
    readonly (DrawLayer Plain, DrawLayer Light)[] holes;
    int digit = -1;
    bool seen = true;

    public CountDigit(NativeWindowCanvas canvas, NativePictures pics, DrawLayer around)
    {
        this.pics = pics;
        film = new NoticeFilm(canvas, pics, under = canvas.NewLayer(around), Clip, Rules);
        holes = Array.ConvertAll(Pictures, p => film.Hole(p) is { } hole ? (hole, canvas.NewLayer(hole, true)) : default);
    }

    public static void Ask(NativePictures pics)
    {
        NoticeFilm.Ask(pics, Clip, Rules);
        foreach (string p in Pictures) for (int d = 0; d < 10; d++) pics.Get($"{Clip}/{p}", d);
    }

    /// <summary>Shows a digit; none for one below 0 or an age below 0.</summary>
    public void Show(int number, int age)
    {
        bool shows = number is >= 0 and < 10 && age >= 0;
        if (shows != seen) RenderingServer.CanvasItemSetVisible(under.Id, seen = shows);
        if (!shows) return;
        if (number != digit)
        {
            digit = number;
            for (int i = 0; i < holes.Length; i++)
            {
                if (holes[i].Plain is not { } plain) continue;
                var picture = pics.Get($"{Clip}/{Pictures[i]}", 9 - digit);     // the movie counts down
                plain.Clear();
                holes[i].Light.Clear();
                NativeWindowCanvas.DrawPicture(plain, picture, Vector2.Zero);
                NativeWindowCanvas.DrawPicture(holes[i].Light, picture, Vector2.Zero, true);
            }
        }
        film.Show(Math.Min(age, film.Frames - 1));
    }
}
