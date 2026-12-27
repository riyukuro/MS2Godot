using System;
using System.Collections.Generic;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Touch;
using Kind = Ms2.Ui.Hud.NativeSidePopup.Kind;

namespace Ms2Godot.Ui;

/// <summary>
/// Port extension, not in the client: the npc talk at the side on a phone. There the original's place is the player's stick, buffs or
/// quests, so each popup stands at the upper edge like the small talk of a quest, clear of all the player holds, in a form for fingers.
/// The button a popup folds into keeps its place among the parts at the edge.
/// </summary>
public partial class HudScene
{
    static readonly Kind[] SidePopupKinds = [Kind.Talk, Kind.FieldWar, Kind.Wedding, Kind.Bottom, Kind.CutIn, Kind.Movie];

    readonly Rect2[] sideTalkBoxes = new Rect2[SidePopupKinds.Length];
    readonly List<FitBox> sideTalkTaken = [];
    long sideTalkSeen;
    int sideTalkRoom;
    bool sideTalkCovers;        // one lies over the quest strip, which is away meanwhile

    /// <summary>How far down the popups at the upper edge reach, 0 while there is none.</summary>
    float SideTalkFoot
    {
        get
        {
            float foot = 0f;
            foreach (var box in sideTalkBoxes) if (box.Size.X > 0f && box.Position.Y < GetViewport().GetVisibleRect().Size.Y * .3f) foot = Mathf.Max(foot, box.End.Y);
            return foot;
        }
    }

    bool PopupsCoverQuests => smallTalkCovers || sideTalkCovers;

    /// <summary>Per frame, after the small talk. Nothing is asked while no popup shows.</summary>
    void TickPhoneSidePopup()
    {
        if (sidePopup?.Native is not { Any: true } part || sidePopupMovie is not { View: not null, Released: false } m)
        {
            LeaveSideTalk();
            return;
        }
        if (!PhoneHelps)
        {
            if (!part.Phone) return;
            part.Phone = false;
            part.Finger = 0;
            foreach (var kind in SidePopupKinds) part.SeatAt(kind, false, null);
            LeaveSideTalk();
            return;
        }
        part.Phone = true;
        TakePhoneHelpRoom();
        var stage = m.View.GetGlobalTransformWithCanvas();
        var (x0, y0) = m.Host.Entity is AsDisplayObject e ? e.LocalToGlobal(0, 0) : default;
        var origin = stage * new Vector2((float)x0, (float)y0);
        var (x1, y1) = m.Host.Entity is AsDisplayObject same ? same.LocalToGlobal(1, 0) : (1, 0);
        float unit = (stage * new Vector2((float)x1, (float)y1)).X - origin.X;
        if (unit <= 0f) return;
        part.Finger = PhoneMetrics.TapMm * touchLayout.PxPerMm / unit;
        var seen = new HashCode();
        seen.Add(helpRooms);
        seen.Add(origin);
        seen.Add(unit);
        seen.Add(PhoneUi.ScreenOf(GetWindow()).Layout);
        seen.Add(Settings.TextSize);
        seen.Add(SmallTalkBox);
        foreach (var kind in SidePopupKinds)
            if (part.Shown(kind) is { } p) { seen.Add(p.Turn); seen.Add(part.PhoneBox(kind)); }
            else seen.Add(0);
        int room = part.ButtonRoom.GetHashCode();
        if (room != sideTalkRoom)
        {
            sideTalkRoom = room;
            MeasureTouchPlacesAgain();
        }
        long now = (uint)seen.ToHashCode() | 1L << 40;
        if (now == sideTalkSeen) return;
        sideTalkSeen = now;

        var metrics = PhoneUi.MetricsFor(GetWindow(), PhoneHouseWindow.LayoutWidth);
        float gap = metrics.Gap;
        var area = new FitBox(metrics.SafeLeft + gap, metrics.SafeTop + gap, metrics.SafeRight - metrics.SafeLeft - 2 * gap, metrics.SafeBottom - metrics.SafeTop - 2 * gap);
        sideTalkTaken.Clear();
        sideTalkTaken.AddRange(helpTaken);
        Take(SmallTalkBox);
        if (TouchPlaceBox(TouchHudPart.SidePopup) is var button && (part.FoldOf(Kind.FieldWar) ?? part.FoldOf(Kind.Wedding)) != null) Take(button);
        bool covers = false;
        for (int i = 0; i < SidePopupKinds.Length; i++)
        {
            var kind = SidePopupKinds[i];
            sideTalkBoxes[i] = default;
            if (part.Shown(kind) == null) continue;
            var box = part.PhoneBox(kind);
            var own = new FitBox((float)box.X, (float)box.Y, (float)box.W, (float)box.H);
            float letter = (float)NativeSidePopup.LetterOf(kind), press = (float)NativeSidePopup.ButtonOf(kind);
            float least = press > 0f ? metrics.Tap / press : unit * .4f;
            float most = Mathf.Max(letter > 0f ? metrics.Least * Settings.TextSize / 100f / letter : unit * .6f, least);
            var at = WindowFit.Upper(own, area, sideTalkTaken, gap, most, least);
            if (at == null)
            {
                // rather over the quests for its seconds than with buttons a finger misses
                at = WindowFit.Upper(own, area, WithoutQuests(), gap, most, least);
                covers |= at != null;
            }
            var to = at ?? WindowFit.Clear(own, area, sideTalkTaken, gap, most) ?? WindowFit.One(own, own, area, most);
            part.SeatAt(kind, false, ((to.X - origin.X) / unit, (to.Y - origin.Y) / unit, to.Scale / unit));
            var lies = to.Of(own);
            Take(sideTalkBoxes[i] = new Rect2(lies.X, lies.Y, lies.W, lies.H));
        }
        CoverBySideTalk(covers);

        void Take(Rect2 box) { if (box.Size.X > 0f && box.Size.Y > 0f) sideTalkTaken.Add(new FitBox(box.Position.X, box.Position.Y, box.Size.X, box.Size.Y)); }
    }

    readonly List<FitBox> sideTalkOver = [];

    List<FitBox> WithoutQuests()
    {
        var strip = TouchPlaceBox(TouchHudPart.QuestStrip);
        sideTalkOver.Clear();
        foreach (var box in sideTalkTaken) if (box != new FitBox(strip.Position.X, strip.Position.Y, strip.Size.X, strip.Size.Y)) sideTalkOver.Add(box);
        return sideTalkOver;
    }

    void LeaveSideTalk()
    {
        if (sideTalkSeen == 0) return;
        sideTalkSeen = 0;
        Array.Clear(sideTalkBoxes);
        CoverBySideTalk(false);
    }

    void CoverBySideTalk(bool covers)
    {
        if (sideTalkCovers == covers) return;
        sideTalkCovers = covers;
        FoldTouchMovies();
    }
}
