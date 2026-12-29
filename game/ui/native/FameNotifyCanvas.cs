using System;
using System.Collections.Generic;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The banner of an alliance, drawn from <see cref="NativeFameNotify"/> with the clips of the player's own movie file: its words are
/// written once, then only its layers move and fade.</summary>
public sealed partial class FameNotifyCanvas : NativeWindowCanvas
{
    public const string Movie = "uifamecontentsnotify";
    static readonly StringName NodeName = "FameNotify";
    const string Said = "textMovie/textField", Gauge = "gauge", GaugeClip = "UIFameQuestNotify_StatusBar", Points = "m_statusValue/textField";
    /// <summary>How far under the field's own place the movie writes the gauge's number.</summary>
    const float NumberDown = 2;
    const float MaskHigh = 34;
    static readonly NoticeFilm.Rules Rules = new() { Holes = [Gauge], GoesOn = true, Begins = [("textMovie", 72)] }, GaugeRules = new() { Cuts = true, GoesOn = true };

    sealed class Sheet { public DrawLayer Under; public NoticeFilm Film, Gauge; public NoticeFilm.Words Said, Points; }

    readonly NativeFameNotify part;
    readonly Dictionary<string, Sheet> sheets = new();
    readonly Action<NoticeFilm.Words, Color?> write, writeNumber;
    Sheet up;

    public FameNotifyCanvas(NativeFameNotify part, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, part, assets, art, image, missing)
    {
        this.part = part;
        write = (w, _) => DrawRich(w.Layer, w.Field, w.Text, Vector2.Zero, shrinks: true);
        writeNumber = (w, _) => DrawText(w.Layer, w.Field, w.Text, new Vector2(0, NumberDown));
        Name = NodeName;
    }

    /// <summary>All the pictures of the banners.</summary>
    public static void Ask(NativePictures pics)
    {
        foreach (string a in NativeFameNotify.Alliances)
            foreach (string kind in new[] { NativeFameNotify.Opening, NativeFameNotify.Ending }) NoticeFilm.Ask(pics, NativeFameNotify.Clips + kind + a, Rules);
        NoticeFilm.Ask(pics, GaugeClip, GaugeRules);
    }

    protected override void Make() { }

    protected override void Fill()
    {
        bool anew = part.TakeAnew();
        if (part.Frame < 0) { Put(null); part.Drawn(); return; }
        if (!sheets.TryGetValue(part.Clip, out var sheet))
        {
            sheet = sheets[part.Clip] = new Sheet { Under = NewLayer() };
            sheet.Film = new NoticeFilm(this, pics, sheet.Under, NativeFameNotify.Clips + part.Clip, Rules);
            sheet.Said = sheet.Film.Text(Said);
            if (sheet.Film.Hole(Gauge) is { } gauge) sheet.Points = (sheet.Gauge = new NoticeFilm(this, pics, gauge, GaugeClip, GaugeRules)).Text(Points);
        }
        Put(sheet);
        if (anew)
        {
            sheet.Film.Renew();
            sheet.Said?.Say(part.Text);
            sheet.Points?.Say(part.Points);
            sheet.Gauge?.Renew();
        }
        sheet.Film.Show(part.Frame);
        sheet.Film.Write(write);
        if (sheet.Gauge != null && part.Frame >= NativeFameNotify.GaugeFrom)
        {
            sheet.Gauge.Cut(new Rect2(0, 0, (float)part.Filled, MaskHigh));
            sheet.Gauge.Show(Math.Min(part.Frame - NativeFameNotify.GaugeFrom + 1, sheet.Gauge.Frames - 1), part.Frame - NativeFameNotify.GaugeFrom + 1);
            sheet.Gauge.Write(writeNumber);
        }
        part.Drawn();
    }

    void Put(Sheet to)
    {
        if (up == to) return;
        if (up != null) RenderingServer.CanvasItemSetVisible(up.Under.Id, false);
        if ((up = to) != null) RenderingServer.CanvasItemSetVisible(up.Under.Id, true);
    }
}
