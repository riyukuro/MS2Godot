using System.Collections.Generic;
using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Touch;

namespace Ms2Godot.Ui;

/// <summary>
/// Port extension, not in the client: the two lists of keys at home, of the build mode and of the free camera, with the compact controls.
/// The client puts them left of the minimap at a PC's size; here their letters have a phone's size and they stand clear of the chat's button,
/// the minimap and what a thumb needs. A tap on one closes it.
/// </summary>
public partial class HudScene
{
    /// <summary>One of the two: its movie while it is placed by this, what it shows in the movie's units, and where that is on the screen.</summary>
    sealed class PhoneHelp
    {
        public MovieDialog Movie;
        public long Seen;
        public FitBox Own, At;
    }

    /// <summary>The height of their letters in the movies' units.</summary>
    const float HelpLetter = 15f;
    /// <summary>Smaller than this share of the wanted size a list rather lies over the bars and the build mode's row.</summary>
    const float HelpSmall = .8f;

    readonly PhoneHelp buildKeys = new(), cameraKeys = new();
    readonly List<FitBox> helpTaken = new(), helpTakenWas = new();
    int helpRooms;                      // counts the changes of helpTaken
    int helpNeeded, helpWanted;         // of helpTaken: the first ones are always kept clear, the next ones before the bars

    ((int, int, int, int, int), int) helpScreen;

    bool PhoneHelps => touchPlaced && touchLayout.IsCompact && PhoneUi.Chosen(GetWindow());

    bool CameraHelpOpen => cameraModeHelpMovie != null && cameraModeHelp?.IsClosed == false;

    /// <summary>Per frame. Nothing is asked while neither list is open, and nothing placed while nothing changed.</summary>
    void TickPhoneHelps()
    {
        if (constructHelpMovie == null && cameraModeHelpMovie == null)
        {
            ForgetHelp(buildKeys);
            ForgetHelp(cameraKeys);
            return;
        }
        var build = ConstructHelpOpen ? constructHelpMovie : null;
        var camera = CameraHelpOpen ? cameraModeHelpMovie : null;
        if (!PhoneHelps)
        {
            GiveHelpBack(buildKeys);
            GiveHelpBack(cameraKeys);
            return;
        }
        bool moved = TakePhoneHelpRoom();
        moved |= FollowHelp(buildKeys, build) | FollowHelp(cameraKeys, camera);
        var screen = (PhoneUi.ScreenOf(GetWindow()).Layout, Settings.TextSize);
        if (!moved && screen == helpScreen) return;
        helpScreen = screen;
        var m = PhoneUi.MetricsFor(GetWindow(), PhoneHouseWindow.LayoutWidth);
        float gap = m.Gap, scale = m.Least * Settings.TextSize / 100f / HelpLetter;
        var area = new FitBox(m.SafeLeft + gap, m.SafeTop + gap, m.SafeRight - m.SafeLeft - 2 * gap, m.SafeBottom - m.SafeTop - 2 * gap);
        PlaceHelp(buildKeys, area, gap, scale);
        PlaceHelp(cameraKeys, area, gap, scale);
    }

    /// <summary>What stands on the screen; true: something is elsewhere now.</summary>
    bool TakePhoneHelpRoom()
    {
        helpTaken.Clear();
        Take(TouchPlaceBox(TouchHudPart.ChatLine));
        Take(TouchPlaceBox(TouchHudPart.Minimap));
        Take(touchMenuBox);
        helpNeeded = helpTaken.Count;
        foreach (var part in BesideNotices) if (part is not (TouchHudPart.ChatLine or TouchHudPart.Minimap)) Take(TouchPlaceBox(part));
        for (int i = 0; i < PhoneCardBoxes; i++) Take(PhoneCardBox(i));
        Take(PhoneFurnitureBox);
        Take(LabConsoleBox);
        Take(new Rect2((float)portalBox.X, (float)portalBox.Y, (float)portalBox.W, (float)portalBox.H));
        float r = touchLayout.StickRadius;
        Take(new Rect2(touchLayout.StickX - r, touchLayout.StickY - r, 2 * r, 2 * r));
        for (var b = TouchButton.Slot1; b < TouchButton.Cancel; b++)
            if (touchLayout.Radius(b) is > 0f and var at) Take(new Rect2(touchLayout.X(b) - at, touchLayout.Y(b) - at, 2 * at, 2 * at));
        helpWanted = helpTaken.Count;
        Take(TouchPlaceBox(TouchHudPart.BossBar));
        Take(TouchPlaceBox(TouchHudPart.StatBar));
        Take(TouchPlaceBox(TouchHudPart.CastBar));
        bool same = helpTaken.Count == helpTakenWas.Count;
        for (int i = 0; same && i < helpTaken.Count; i++) same = helpTaken[i] == helpTakenWas[i];
        if (same) return false;
        helpTakenWas.Clear();
        helpTakenWas.AddRange(helpTaken);
        helpRooms++;
        return true;

        void Take(Rect2 box) { if (box.Size.X > 0f && box.Size.Y > 0f) helpTaken.Add(new FitBox(box.Position.X, box.Position.Y, box.Size.X, box.Size.Y)); }
    }

    /// <summary>Another movie, or another size of what it shows.</summary>
    static bool FollowHelp(PhoneHelp help, MovieDialog movie)
    {
        if (movie == null) { bool was = help.Movie != null; ForgetHelp(help); return was; }
        if (help.Movie == movie && help.Seen == Ms2.Avm2.Flash.AsDisplayObject.Changes) return false;
        (help.Movie, help.Seen) = (movie, Ms2.Avm2.Flash.AsDisplayObject.Changes);
        var b = movie.Host.Controller.ShownBounds();
        var own = new FitBox(b.X, b.Y, b.Width, b.Height);
        if (own == help.Own) return false;
        help.Own = own;
        return true;
    }

    static void ForgetHelp(PhoneHelp help) => (help.Movie, help.Own, help.At) = (null, default, default);

    void PlaceHelp(PhoneHelp help, FitBox area, float gap, float scale)
    {
        help.At = default;
        if (help.Movie == null || !(help.Own.W > 0f && help.Own.H > 0f)) return;
        var other = help == cameraKeys ? buildKeys.At : default;
        FitPlace? place = null;
        foreach (int count in new[] { helpTaken.Count, helpWanted, helpNeeded })
        {
            var taken = helpTaken.GetRange(0, count);
            if (other.W > 0f) taken.Add(other);
            place = WindowFit.Clear(help.Own, area, taken, gap, scale);
            if (place is { } p && p.Scale >= scale * HelpSmall) break;
        }
        var at = place ?? WindowFit.One(help.Own, help.Own, area, scale);
        help.Movie.PlacedByOwner = true;
        help.Movie.Host.Controller.DragTaken = () => true;
        help.Movie.FitTo(at);
        help.Movie.Raise(CommonDepth.Dialog);       // the build mode's palette is a list over the whole height too
        help.At = at.Of(help.Own);
    }

    /// <summary>The client's place and size again.</summary>
    static void GiveHelpBack(PhoneHelp help)
    {
        if (help.Movie is { } m && IsInstanceValid(m) && !m.Released)
        {
            m.Host.Controller.DragTaken = null;
            m.PlacedByOwner = false;
            m.FitTo(null);
            m.Raise(-1);
        }
        ForgetHelp(help);
    }

    static bool HelpHas(PhoneHelp help, Vector2 at) => help.Movie != null && at.X >= help.At.X && at.X < help.At.Right && at.Y >= help.At.Y && at.Y < help.At.Bottom;

    CompactSpot PhoneHelpAt(Vector2 at) => HelpHas(buildKeys, at) ? CompactSpot.BuildKeys : HelpHas(cameraKeys, at) ? CompactSpot.CameraKeys : CompactSpot.None;
}
