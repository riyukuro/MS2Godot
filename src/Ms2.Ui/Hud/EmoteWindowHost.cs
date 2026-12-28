using System.Globalization;
using Ms2.Avm2.Flash;
using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

/// <summary>The emotes drawn by the engine, on the stage of the dialogs. What the window reports reaches its controller as the movie's
/// callbacks do; an emote that is dragged is a slot that a quick slot takes the skill of.</summary>
public sealed class EmoteWindowHost : PlacedWindowHost
{
    public readonly EmoteWindow Window;
    /// <summary>The emote under the mouse on the way to a quick slot, 0 for none.</summary>
    public uint DragEmote { get; private set; }

    /// <param name="released">The controller lets go of the window's view.</param>
    public EmoteWindowHost(UiController controller, EmoteView view, Action released) : this(controller, new EmoteWindow(view), released) { }

    EmoteWindowHost(UiController controller, EmoteWindow window, Action released) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, released);
        window.EmoteDrag = id => StartSlotDrag(SlotName(id));
    }

    protected override void Built(AsMovieClip e)
    {
        if (!Window.View.HasTools) return;
        AddField(e, "m_inputSearch", EmoteView.SearchChars, Window.At.SearchX + EmoteWindow.TextX, Window.At.SearchY + EmoteWindow.TextY, EmoteWindow.CrossX - EmoteWindow.TextX, 20.8);
        Window.View.TakeLine(Window.Field);
    }

    const int TipOverLeft = 5;
    protected override void ShowTooltip(in Place at)
    {
        switch ((EmoteSpot)at.Part)
        {
            // the box stands beside the whole tile, not beside the picture in it
            case EmoteSpot.Emote or EmoteSpot.Star when Window.On(at.Hit) is { } e && Window.View.Tip(e.Id) is { } tip:
                double inside = (EmoteSpot)at.Part == EmoteSpot.Star ? EmoteWindow.StarIn : EmoteWindow.SlotIn;
                Tooltip(Host.ToAs(tip), at.X - inside, at.Y - inside, EmoteWindow.TileWidth, Window.TileHigh);
                break;
            case EmoteSpot.Key: TextTooltip(Localize(EmoteView.KeyHint), at.X, at.Y, at.Width, at.Height, TipOverLeft); break;
        }
    }

    protected override bool SameTooltip(PlaceHit from, PlaceHit to) => from.Index == to.Index && EmoteWindow.InTile(from) && EmoteWindow.InTile(to);

    // one press of the pad's button does an emote in every version
    protected override void PadPress(in PadPart p, PadMenu menu)
    {
        if ((EmoteSpot)p.Kind == EmoteSpot.Emote) Window.Use(new(p.Kind, p.Index)); else base.PadPress(p, menu);
    }

    /// <summary>The star and the look at an emote are lines of its list: the pad would stand on every star on its way otherwise.</summary>
    protected override bool PadHasLines(in PadPart p) => (EmoteSpot)p.Kind == EmoteSpot.Emote && (Window.View.HasTools || Window.View.HasKeys) && Window.On(new(p.Kind, p.Index)) != null;
    protected override void PadLines(in PadPart p, PadMenu menu)
    {
        if (!PadHasLines(p)) return;
        var v = Window.View;
        uint id = Window.On(new(p.Kind, p.Index)).Id;
        menu.Title = v.NameOf(id);
        if (v.HasTools) menu.Add(Localize(PhoneEmoteWindow.FavoritesLabel), () => v.PickFavorite(id));
        if (v.HasKeys) menu.Add(Localize("$s_ms2godot_bag_preview"), () => v.Preview(id));
    }

    // ---- the emotes as slots

    const string Slot = "emote.";
    public static string SlotName(uint id) => Slot + id.ToString(CultureInfo.InvariantCulture);
    /// <summary>The emote of a slot's name, 0 for another name.</summary>
    public static uint EmoteOf(string slot) => slot != null && slot.StartsWith(Slot, StringComparison.Ordinal) && uint.TryParse(slot.AsSpan(Slot.Length), NumberStyles.None, CultureInfo.InvariantCulture, out uint id) ? id : 0;

    protected override string SlotAt(double x, double y) => Window.HitTest(x, y) is { Part: (int)EmoteSpot.Emote } h && Window.On(h) is { } e ? SlotName(e.Id) : null;
    protected override long ItemIn(string binding) => Window.View.Find(EmoteOf(binding)) is { } e ? e.Id : 0;
    protected override void Dragged(string binding) => DragEmote = binding == null ? 0 : EmoteOf(binding);
}
