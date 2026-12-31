using System;
using System.Collections.Generic;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>What introduces a round and shows its result, drawn from <see cref="NativeEventIntroduce"/> with the clips of the player's own
/// movie file. Each clip is made the first time it plays.</summary>
public sealed partial class EventIntroduceCanvas : NativeWindowCanvas
{
    public const string Movie = "uieventintroduce";
    static readonly StringName NodeName = "EventIntroduce";
    const string Ones = "digit1", Tens = "digit10";
    static readonly NoticeFilm.Rules Digits = new() { Holes = [Ones, Tens] };
    // some movie files leave the names of a result's pictures out: those are then the clip's own
    static readonly string[] Results = ["", "result", "resultEff"];
    static readonly NoticeFilm.Rules Looks = new() { States = Results };
    static readonly Dictionary<string, NoticeFilm.Rules> Clips = new()
    {
        [NativeEventIntroduce.Round] = Digits, [NativeEventIntroduce.Result] = Looks, [NativeEventIntroduce.FinalRound] = null, [NativeEventIntroduce.Fight] = null,
    };

    sealed class Sheet { public DrawLayer Under; public NoticeFilm Film; public CountDigit Ones, Tens; }

    readonly NativeEventIntroduce part;
    readonly Dictionary<string, Sheet> sheets = new();
    Sheet up;

    public EventIntroduceCanvas(NativeEventIntroduce part, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, part, assets, art, image, missing)
    {
        this.part = part;
        Name = NodeName;
    }

    /// <summary>All the pictures of it.</summary>
    public static void Ask(NativePictures pics)
    {
        foreach (var (clip, rules) in Clips) NoticeFilm.Ask(pics, clip, rules);
        CountDigit.Ask(pics);
    }

    protected override void Make() { }

    protected override void Fill()
    {
        bool anew = part.TakeAnew();
        var sheet = part.Frame < 0 ? null : SheetOf(part.Clip);
        if (sheet != up)
        {
            if (up != null) RenderingServer.CanvasItemSetVisible(up.Under.Id, false);
            if ((up = sheet) != null) RenderingServer.CanvasItemSetVisible(up.Under.Id, true);
        }
        if (sheet != null)
        {
            if (anew)
            {
                RenderingServer.CanvasItemSetTransform(sheet.Under.Id, new Transform2D(0, new Vector2((float)part.Left, 0)));
                foreach (string name in Results) sheet.Film.Pose(name, part.Look);
            }
            sheet.Film.Show(part.Frame, part.Age, part.Goes);
            // a number below ten is one digit, in the place of the tens
            sheet.Ones?.Show(part.Number > 9 ? part.Number % 10 : -1, part.DigitAge);
            sheet.Tens?.Show(part.Number > 9 ? part.Number / 10 : part.Number, part.DigitAge);
        }
        part.Drawn();
    }

    Sheet SheetOf(string clip)
    {
        if (sheets.TryGetValue(clip, out var sheet)) return sheet;
        sheet = sheets[clip] = new Sheet { Under = NewLayer() };
        sheet.Film = new NoticeFilm(this, pics, sheet.Under, clip, Clips[clip]);
        if (sheet.Film.Hole(Ones) is { } ones) sheet.Ones = new CountDigit(this, pics, ones);
        if (sheet.Film.Hole(Tens) is { } tens) sheet.Tens = new CountDigit(this, pics, tens);
        return sheet;
    }
}
