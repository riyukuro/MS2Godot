using System;
using System.Runtime.InteropServices;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Formats.Options;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Touch;

namespace Ms2Godot.Ui;

/// <summary>
/// Port extension, not in the client: the compact touch controls (option "Compact controls", by itself on a phone). The menu is one
/// icon that opens the others and the emotes, the portrait, the top row, the map's bar and the level-up icon; the map is small and a tap opens the
/// large one; the buffs are five at most and a tap on the health globe shows all; the skills go faint outside a fight. One of the
/// three is open at a time, and a tap into the world or a window that opens closes it. The movies that are put away run on
/// (<see cref="MovieDialog.Folded"/>), and every part keeps its place while they are.
/// </summary>
public partial class HudScene
{
    enum TouchOpen : byte { None, Menu, Map, Buffs }

    /// <summary>What a tap on the compact controls' own pieces does.</summary>
    enum CompactSpot : byte { None, Menu, Map, Buffs, Emotes, Server, Help, BuildKeys, CameraKeys }

    /// <summary>Stage units: the small map, its bar comes on top of its height with the menu.</summary>
    const float TouchMapW = 268f, TouchMapH = 180f, TouchMapBar = (float)NativeMinimap.PanelY;
    /// <summary>The compact buffs: how many show, their shape with the "+N", and the shape that shows all.</summary>
    const int CompactBuffs = 5, CompactBuffColumns = 3, CompactBuffRows = 2, AllBuffColumns = 12, AllBuffRows = 5;
    /// <summary>Stage units: the help stands under the boss bar's place, or in it.</summary>
    const float TouchHelpTop = 145f;

    /// <summary>The lines of the help, in the language of the HUD; one array, so that they are measured once.</summary>
    string[] TouchHelpLines => touchHelpLines ??=
        [assets.Str("$s_ms2godot_touch_help_page"), assets.Str("$s_ms2godot_touch_help_potion"), assets.Str("$s_ms2godot_touch_help_menu")];
    string[] touchHelpLines;

    TouchOpen touchOpen;
    readonly CompactSpot[] touchSpots = new CompactSpot[TouchFingers];
    readonly TouchFade touchFade = new();
    TouchCorner touchCorner;
    Rect2 touchMenuBox, touchHelpBox, touchEmotesBox, touchServerBox;
    int touchEmotesCell = -1;               // the open menu's cell with the emotes' entry, which the original's menu has not
    int touchServerCell = -1;               // and the one that hides what a server shows, beyond it
    Vector2 touchMenuAt;                    // the outermost entry's button in it, as the movie has it
    string touchMenuLayer, touchMenuWords, touchCloseWords, touchEmoteWords, touchServerWords;
    bool touchFolding;                      // some movies may be folded
    bool windowOver;                        // a window has a phone's screen
    uint touchAway;                         // a bit for each of MayGoAway that no place is free for: at home it would be under the skills
    MinimapView touchMapSmall, touchMapTitled, touchMapLarge;
    double touchMapStage;

    /// <summary>The large map is open: what else stands on the left half is put away.</summary>
    public bool TouchMapOpen => touchPlaced && touchOpen == TouchOpen.Map;

    static bool TouchCompactWanted(Vector2 size, float dpi) => Settings.TouchCompactControls switch
    {
        TouchOptions.Mode.On => true,
        TouchOptions.Mode.Off => false,
        _ => TouchHudPlaces.IsPhone(size.X, size.Y, dpi),
    };

    void SetTouchOpen(TouchOpen open)
    {
        if (open == touchOpen) return;
        touchRests |= open == TouchOpen.Menu;       // an icon that comes up under the last tap's mouse would open its list
        TouchMouseAway(GetViewport());      // an icon's list goes with the menu
        if (open != TouchOpen.None)    // one of them is open at a time
        {
            phoneChat?.Close();
            ClosePhoneHousePage();
            ClosePhoneFurniture();
        }
        if (open == TouchOpen.Menu) gameMenu?.EntriesSeen();
        if (touchOpen == TouchOpen.Menu) FoldNotice();
        (touchOpen, touchMapLarge, touchPlaceLayout) = (open, null, -1);    // the parts are placed again
    }

    /// <summary>What of the compact controls' own lies under a finger; buttons and windows were asked before.</summary>
    CompactSpot TouchSpotAt(Vector2 at)
    {
        if (PhoneHelpAt(at) is var keys && keys != CompactSpot.None) return keys;
        if (!touchPlaced || !touchLayout.IsCompact || TouchListAt(at) || PhoneNoticeAt(at) || PhoneChatAt(at) || PhoneCardAt(at) || PhoneFurnitureAt(at)) return CompactSpot.None;
        if (touchHelpBox.HasPoint(at)) return CompactSpot.Help;
        if (touchMenuBox.HasPoint(at)) return CompactSpot.Menu;
        if (touchEmotesBox.HasPoint(at)) return CompactSpot.Emotes;
        if (touchServerBox.HasPoint(at)) return CompactSpot.Server;
        if (minimapSide?.Native is { Forced: false } map && MovieDialog.IsViewShown(minimap))
        {
            // the bar with its buttons is the map's own
            var box = touchOpen == TouchOpen.Map ? TouchRect(minimap, (AsDisplayObject)minimap.Host.Entity, new RectD(0, 0, map.Width, map.PanelBottom)) : TouchPlaceBox(TouchHudPart.Minimap);
            float bar = map.HasTitle ? (float)map.PanelTop * touchUnits[(int)TouchHudPart.Minimap] : 0f;
            if (box.GrowSide(Side.Top, -bar).HasPoint(at)) return CompactSpot.Map;
        }
        return TouchPlaceBox(TouchHudPart.StatBar).HasPoint(at) ? CompactSpot.Buffs : CompactSpot.None;
    }

    /// <summary>There are buffs to open, and they are drawn in a shape of ours: the movie's own icons always show all.</summary>
    bool TouchHasBuffs => playerInfo is { BuffStrip: not null, Effects.Active: > 0 };

    void TapTouchSpot(CompactSpot spot)
    {
        if (spot == CompactSpot.Help) Settings.SaveTouchHelpRead();
        else if (spot == CompactSpot.BuildKeys) SetConstructHelp(false);
        else if (spot == CompactSpot.CameraKeys) SetCameraModeHelp(false);
        else if (spot == CompactSpot.Emotes)
        {
            SetTouchOpen(TouchOpen.None);
            if (!DynamicActionOpen) OpenDynamicAction();
        }
        else if (spot == CompactSpot.Server)
        {
            SetTouchOpen(TouchOpen.None);
            SwitchServerBlocks(byKey: false);
        }
        else
        {
            var open = spot switch { CompactSpot.Menu => TouchOpen.Menu, CompactSpot.Map => TouchOpen.Map, _ => TouchOpen.Buffs };
            if (open == TouchOpen.Buffs && !TouchHasBuffs) return;
            SetTouchOpen(touchOpen == open ? TouchOpen.None : open);
        }
        UiSound.Play(UiSound.ButtonClick);
    }

    /// <summary>Before the parts are measured: what is put away, and the map's form.</summary>
    void SyncTouchCompact()
    {
        SizeEventWidgets();
        SizeAdPush();
        FoldTouchMovies();
        SyncTouchMap();
    }

    void FoldTouchMovies()
    {
        bool compact = touchPlaced && touchLayout.IsCompact;
        SizeHighlightMenu();
        if (playerInfo != null) playerInfo.MessageLift = compact ? bottomAlign.Height : 0;     // a quest's progress over the icons at the health globe
        bool page = phoneHouse != null && housePage;
        // one place for the two rankings: the party's own has it while it is open, as the player asked for it
        bool oneMeter = touchPlaced && PartyDpsOpen && ChaosDpsOpen;
        if (!compact && !phoneChatOpen && !windowOver && !page && !oneMeter && !touchFolding) return;
        if (!compact) touchAway = 0;
        touchFolding = compact || phoneChatOpen || windowOver || page || oneMeter;
        bool menu = compact && touchOpen != TouchOpen.Menu, map = compact && touchOpen == TouchOpen.Map;
        FoldTouchMovie(gameMenuMovie, menu || noticeOver);
        FoldTouchMovie(upperHud, menu || noticeOver);
        FoldTouchMovie(notice, menu || !noticeOver && TouchAway(TouchHudPart.Notice));
        if (eventWidgets != null) foreach (var m in eventWidgets) FoldTouchMovie(m, menu);
        FoldTouchMovie(adPushMovie, menu);
        // at home: the owner's words, the house's tools and its points stand where a PC has room; here that is over the quests and the chat.
        // The page for fingers has all of it
        bool house = menu || page;
        FoldTouchMovie(homeInfoMovie, house);
        FoldTouchMovie(homeMenuMovie, house);
        FoldTouchMovie(housingPointMovie, house);
        FoldTouchMovie(homeResizeMovie, house);
        // the large map has their room
        bool popupAway = map || phoneChatOpen || windowOver || compact && touchOpen == TouchOpen.Menu;    // it stands over the open chat's tabs
        FoldTouchMovie(sidePopupMovie, popupAway);
        if (sidePopup != null) sidePopup.Away = popupAway;
        FoldTouchMovie(targetBar, map || compact && TouchBossAway);
        FoldTouchMovie(killCount, map);
        FoldTouchMovie(survivalKillLogMovie, map);
        FoldTouchMovie(partyDpsMovie, map || noticeOver);
        FoldTouchMovie(chaosDpsMovie, map || noticeOver || oneMeter);
        FoldTouchMovie(individualDpsMovie, map || noticeOver);
        FoldTouchMovie(partyMovie, map || PopupsCoverQuests || noticeOver || TouchAway(TouchHudPart.Party));
        FoldTouchMovie(questGuide, map || phoneChatOpen || PopupsCoverQuests || noticeOver || TouchAway(TouchHudPart.Quests));
        // the event's entrance stands over a left-handed chat's line, a phone's card where the map and the menu open
        FoldTouchMovie(globalPortalMovie, globalPortal?.Native is { Phone: true } ? popupAway : phoneChatOpen || windowOver);
        FoldTouchMovie(groupMessenger, map || noticeOver && Settings.TouchLeftHanded || TouchAway(TouchHudPart.GroupChat));
        foreach (var m in messengers) FoldTouchMovie(m.Movie, map || noticeOver && Settings.TouchLeftHanded || TouchAway(TouchHudPart.Chat));
    }

    /// <summary>The phone's chat, a window over a phone's screen, the map's page or the player menu for fingers is open: the guide waits
    /// until it is closed (<see cref="GuideEventController.TipsWait"/>).</summary>
    bool GuideWaits() => phoneChatOpen || phoneHouse is { Open: true } || PhoneWindows.HasScreen || PhoneMapPage != null || phoneMenuFor != null && popupMenu is { IsClosed: false };

    /// <summary>A guide's tip and arrows lie over everything, and their places are a PC's: they are away while <see cref="GuideWaits"/>.
    /// So are the talking guide at the side and an event's entrance under a window.</summary>
    void FoldGuide()
    {
        if (windowOver != PhoneWindows.HasScreen)
        {
            windowOver = !windowOver;
            FoldTouchMovies();
        }
        bool away = GuideWaits();
        // the engine's own arrows find their control in a window over the phone's screen, and nothing else of the guide lies over it
        if (GuideEvent?.Native is { } drawn)
        {
            bool pointed = away && PhoneWindows.HasScreen && !(phoneChatOpen || phoneHouse is { Open: true } || phoneMenuFor != null && popupMenu is { IsClosed: false });
            drawn.OnlyArrows = pointed;
            if (pointed && drawn.Points) away = false;
        }
        if (guideEvent != null && guideEvent.Folded != away) FoldTouchMovie(guideEvent, away);
    }

    /// <summary>Stage units from the window's middle: half the boss bar, the icons at the minimap's side and the small map.</summary>
    const float BossAndMapW = 740f;

    bool TouchAway(TouchHudPart part) => (touchAway & 1u << (int)part) != 0;

    /// <summary>A large interface has no room for the boss bar beside what the menu shows at the minimap.</summary>
    bool TouchBossAway => touchOpen == TouchOpen.Menu
        && touchLayout.Width * .5f - Mathf.Max(touchLayout.InsetRight, touchLayout.HudSide) < BossAndMapW * touchFloor.Unit;

    /// <summary>After the parts were placed: those without a free place are put away, and come back when there is one.</summary>
    void PutTouchPartsAway()
    {
        uint away = 0;
        for (var part = TouchHudPlaces.FirstPlaced; (int)part < TouchParts; part++)
            if (!(compactOn && part == TouchHudPart.Quests) && TouchHudPlaces.MayGoAway(part) && (touchPlaces.Width(part) > 0f ? !touchPlaces.HasPlace(part) : TouchAway(part))) away |= 1u << (int)part;
        if (compactOn)
        {
            // the quests and the party are one panel, with a place under that row
            if (touchPlaces.Width(TouchHudPart.QuestStrip) <= 0f) away |= 1u << (int)TouchHudPart.Quests | 1u << (int)TouchHudPart.Party;
        }
        else if (touchOpen == TouchOpen.Menu && (touchPlaces.Width(TouchHudPart.Party) > 0f ? touchPlaces.OnClockRow(TouchHudPart.Party) : TouchAway(TouchHudPart.Party)))
            away |= 1u << (int)TouchHudPart.Party;
        if (away == touchAway) return;
        touchAway = away;
        FoldTouchMovies();
    }

    readonly List<MovieDialog> touchFolded = new();

    void FoldTouchMovie(MovieDialog m, bool folded)
    {
        if (m == null || m.Folded == folded || !IsInstanceValid(m) || m.Released) return;
        m.Folded = folded;
        touchFolded.RemoveAll(static f => !IsInstanceValid(f) || f.Released || !f.Folded);
        if (folded) touchFolded.Add(m);
    }

    /// <summary>The windows the controls put away: they stay open, so that their coming back with the menu is no new window, which would
    /// close the menu again. 0 B.</summary>
    int FoldedWindows()
    {
        int n = 0;
        foreach (var m in touchFolded)
            if (MovieDialog.IsShownOrFolded(m) && m.Folded && TouchRoute.IsWindow(m.TouchLayer)) n++;
        return n;
    }

    /// <summary>The small map, with its bar while the menu is open, or the large one. It stands in its stage's corner; the table of
    /// places moves it from there.</summary>
    void SyncTouchMap()
    {
        if (minimapSide?.Native is not { } map || minimap == null || !IsInstanceValid(minimap) || minimap.Released) return;
        if (!touchPlaced || !touchLayout.IsCompact)
        {
            if (map.View != null && (map.View == touchMapSmall || map.View == touchMapTitled || map.View == touchMapLarge)) map.Show(null);
            return;
        }
        if (map.TakeClose()) SetTouchOpen(TouchOpen.None);      // the button in its bar, which shows with the large map and the menu
        double stage = minimapSide.Host.Player.StageW;
        if (stage != touchMapStage || touchMapSmall == null)
        {
            touchMapStage = stage;
            touchMapSmall = new MinimapView(stage - TouchMapW, 0, TouchMapW, TouchMapH, Bare: true, Names: false);
            touchMapTitled = new MinimapView(stage - TouchMapW, 0, TouchMapW, TouchMapH + TouchMapBar, Names: false);
        }
        if (touchOpen == TouchOpen.Map) touchMapLarge ??= LargeTouchMap();
        map.Show(touchOpen switch { TouchOpen.Map => touchMapLarge, TouchOpen.Menu => touchMapTitled, _ => touchMapSmall });
    }

    static readonly TouchHudPart[] LargeMapOver = { TouchHudPart.StatBar, TouchHudPart.CastBar };

    /// <summary>The large map: from the safe side to the ring of buttons, above the health globe and the cast bar.</summary>
    MinimapView LargeTouchMap()
    {
        var at = minimap.View.GetGlobalTransformWithCanvas();
        float unit = Mathf.Abs(at.Scale.X), gap = TouchHudPlaces.Gap * unit, left = touchLayout.InsetLeft + gap, right = touchLayout.Width - touchLayout.InsetRight - gap;
        for (var b = TouchButton.Slot1; b < TouchButton.Cancel; b++)
        {
            float r = touchLayout.Radius(b);
            if (r <= 0f) continue;
            if (touchLayout.Mirrored) left = Mathf.Max(left, touchLayout.X(b) + r + gap);
            else right = Mathf.Min(right, touchLayout.X(b) - r - gap);
        }
        float top = touchLayout.InsetTop + gap, foot = touchLayout.Height * .8f;
        foreach (var under in LargeMapOver) if (touchPlaces.Width(under) > 0f) foot = Mathf.Min(foot, touchPlaces.Y(under));
        // the loader keeps the small map's shift
        int i = (int)TouchHudPart.Minimap;
        double x = (left - at.Origin.X) / unit, y = (top - at.Origin.Y) / unit;
        if (touchMoved[i] != null) (x, y) = (x - touchMovedX[i], y - touchMovedY[i]);
        return new MinimapView(Math.Round(x, 2), Math.Round(y, 2), Math.Floor((right - left) / unit), Math.Floor((foot - gap - top) / unit), Whole: true);
    }

    /// <summary>The own character is in a fight, or a boss's bar is up.</summary>
    bool TouchFight => touchPlayer.InBattle || TargetBar is { BossBarShown: true };

    /// <summary>After the parts are placed: how strong the skills show, the menu's icon and the help.</summary>
    void TickTouchCompact(double delta)
    {
        bool compact = touchLayout.IsCompact;
        bool fight = TouchFight;
        bool danger = touchFade.Hit(hudModel.Player.HpCur) | damageEffect is { Low: true };
        touchView.Strength = touchFade.Tick(delta, compact && Settings.TouchFade, fight || danger || touchReader.OnSkills || touchAssigning);
        if (touchCorner == null) return;
        // an open window is drawn over the help and gets its taps; the open chat has the place to itself, and a notice, the
        // field's name or the guide's line crosses it: the help comes when that is over
        touchHelpBox = compact && !PhoneNoticeUp && GuideEvent is not { LineUp: true } && !fight && !phoneChatOpen && touchOpen == TouchOpen.None && touchPlaced && !Settings.TouchHelpRead
            ? TouchHelpPlace(touchCorner.HelpSize(touchLayout.PxPerMm, TouchHelpLines)) : default;
        if (rewardToastBox.Size.X > 0f && rewardToastBox.Intersects(touchHelpBox)) touchHelpBox = default;     // a long title stands as high as the help
        if (touchHelpBox.Size.X <= 0f) touchCorner.HideHelp();
        else touchCorner.ShowHelp(touchHelpBox.Position);
        if (!compact || !touchPlaced || touchPlaces.Width(TouchHudPart.MenuRow) <= 0f || gameMenuMovie == null)
        {
            touchMenuBox = touchEmotesBox = touchServerBox = default;
            touchCorner.HideMenu();
            touchCorner.HideEmotes();
            touchCorner.HideServer();
            return;
        }
        float unit = touchUnits[(int)TouchHudPart.MenuRow], scale = TouchMenu.Scale(unit, touchLayout.PxPerMm) * unit;
        touchMenuBox = TouchCell(TouchHudPart.MenuRow, 0);
        var button = touchMenuAt + new Vector2(TouchMenu.Button, TouchMenu.Button) * .5f;
        bool open = touchOpen == TouchOpen.Menu;
        touchCorner.ShowMenu(Origin(touchMenuBox), scale, touchMenuAt, touchMenuLayer, open ? touchCloseWords ??= assets.Str("$s_common_close") : touchMenuWords,
            !open && gameMenu is { WantsLook: true });
        touchEmotesBox = open && touchEmotesCell > 0 ? TouchCell(TouchHudPart.MenuRow, touchEmotesCell) : default;
        if (touchEmotesBox.Size.X > 0f) touchCorner.ShowEmotes(Origin(touchEmotesBox), scale, touchMenuAt, touchEmoteWords ??= assets.Str("$s_dynamic_title"));
        else touchCorner.HideEmotes();
        touchServerBox = default;
        if (open && touchServerCell > 0)
        {
            touchServerBox = TouchCell(TouchHudPart.MenuRow, touchServerCell);
            touchServerBox.Position += new Vector2(EmotesWords * touchServerBox.Size.X * (touchPlaces.MenuOnLeft(TouchHudPart.MenuRow) ? 1f : -1f), 0f);
            touchCorner.ShowServer(Origin(touchServerBox), scale, touchMenuAt, touchServerWords ??= assets.Str("$s_ms2godot_server_menu"), Settings.ServerHideAll);
        }
        else touchCorner.HideServer();
        // a server's first panel came, or its last one went, while the menu is open: its row is laid again
        if (open && touchServerCell > 0 != (BlocksOfServer is { CanHide: true })) touchPlaceLayout = -1;

        Vector2 Origin(Rect2 cell) => new(Mathf.Round(cell.GetCenter().X) - button.X * scale, Mathf.Round(cell.End.Y - touchMenuFoot * scale));
    }

    int touchHelpAt;        // the place it has

    /// <summary>The help's box in the middle of the window: under the boss bar's place and a meter or the server's lines there, in that (the help is away in a fight), above
    /// the cast bar's, or under the Design Lab's window. It takes the first that is clear of the other parts and keeps it while it is.</summary>
    Rect2 TouchHelpPlace(Vector2 size)
    {
        if (size.X <= 0f) return default;
        for (int i = -1; i < 4; i++)
        {
            var r = At(i < 0 ? touchHelpAt : i);
            if (!TouchHelpFree(r)) continue;
            if (i >= 0) touchHelpAt = i;
            return r;
        }
        // no place is free: rather over a part of the HUD than under the buttons of a house, the strip of its pieces, the Design Lab's
        // window, a fight's meter or a bar of it, or a talk, and under notice buttons only where nothing else is left. Where every place is, it comes when they are gone
        for (int n = 0; n < 8; n++)
        {
            int i = n & 3;
            var r = At(i);
            if (TouchHelpUnder(r) || n < 4 && UnderNotices(r)) continue;
            touchHelpAt = i;
            return r;
        }
        return default;

        Rect2 At(int place)
        {
            float unit = touchFloor.Unit, gap = TouchHudPlaces.Gap * unit;
            float y = place switch
            {
                0 => Mathf.Max(touchLayout.InsetTop + TouchHelpTop * unit, PhoneCardsFoot is > 0f and var cards ? cards + gap : fightBarsBox.Size.X > 0f ? fightBarsFoot + gap : 0f),
                1 => touchLayout.InsetTop + gap,
                3 => LabConsoleBox.End.Y + gap,
                _ => (touchPlaces.Width(TouchHudPart.CastBar) > 0f ? touchPlaces.Y(TouchHudPart.CastBar) : touchLayout.Height * .75f) - gap - size.Y,
            };
            var r = new Rect2(new Vector2((touchLayout.Width - size.X) * .5f, y).Round(), size);
            return place == 0 ? BesideChat(BelowMeters(BelowServerLines(r, gap), gap), gap) : r;
        }

        // a meter may have been put in the middle: the place under it is nearer than the one at the window's foot
        Rect2 BelowMeters(Rect2 r, float gap)
        {
            var first = TouchPlaceBox(TouchHudPart.Meter);
            var (upper, lower) = first.Position.Y <= TouchPlaceBox(TouchHudPart.OwnMeter).Position.Y
                ? (TouchHudPart.Meter, TouchHudPart.OwnMeter) : (TouchHudPart.OwnMeter, TouchHudPart.Meter);
            if (UnderMeter(upper, r)) r.Position = r.Position with { Y = Mathf.Ceil(TouchPlaceBox(upper).End.Y + gap) };
            if (UnderMeter(lower, r)) r.Position = r.Position with { Y = Mathf.Ceil(TouchPlaceBox(lower).End.Y + gap) };
            return r;
        }

        // the chat's line and the quests are drawn over the help's words and its close button: a long language's box moves beside the line where it can, or
        // under them. Where neither is free it stands beside the line on the rim of a skill's button: a tap there puts the help away
        Rect2 BesideChat(Rect2 r, float gap)
        {
            Rect2 under = r, rim = r;
            if (UnderChatLine(r))
            {
                var line = TouchPlaceBox(TouchHudPart.ChatLine);
                bool right = line.GetCenter().X > touchLayout.Width * .5f;
                var aside = new Rect2(new Vector2(right ? Mathf.Floor(line.Position.X - gap - r.Size.X) : Mathf.Ceil(line.End.X + gap), r.Position.Y), r.Size);
                if (aside.Position.X >= touchLayout.InsetLeft + gap && aside.End.X <= touchLayout.Width - touchLayout.InsetRight - gap)
                {
                    if (Readable(aside)) return aside;
                    rim = aside = BelowQuests(aside);      // the chat's line is mostly the longer of the two
                    if (Readable(aside)) return aside;
                }
                under.Position = under.Position with { Y = Mathf.Ceil(line.End.Y + gap) };
            }
            under = BelowQuests(under);
            return under.End.Y <= touchLayout.Height * .75f && Readable(under) ? under : Readable(rim, .5f) ? rim : r;

            Rect2 BelowQuests(Rect2 at) => CompactBox.Intersects(at) ? new(new Vector2(at.Position.X, Mathf.Ceil(CompactBox.End.Y + gap)), at.Size) : at;
        }

        bool Readable(Rect2 r, float share = 1f) => !TouchHelpUnder(r) && !UnderNotices(r) && !UnderTouchButtons(r, share) && !UnderPhoneParts(r);
    }

    /// <summary>The chat's line, and what the quests fill of their room, which is mostly empty: no movie of a part has them.</summary>
    bool UnderPhoneParts(Rect2 r) => UnderChatLine(r) || CompactBox.Intersects(r);

    bool UnderChatLine(Rect2 r) => TouchPlaceBox(TouchHudPart.ChatLine).Intersects(r);

    /// <param name="share">How much of a button's radius counts.</param>
    bool UnderTouchButtons(Rect2 r, float share = 1f)
    {
        for (var b = TouchButton.Slot1; b < TouchButton.Cancel; b++)
            if (touchLayout.Radius(b) is > 0f and var radius && r.Grow(radius * share).HasPoint(new Vector2(touchLayout.X(b), touchLayout.Y(b)))) return true;
        return false;
    }

    bool TouchHelpUnder(Rect2 r) => PhoneCardMeets(r)
        || fightBarsBox.Size.X > 0f && fightBarsBox.Intersects(r) || UnderMeter(TouchHudPart.Meter, r) || UnderMeter(TouchHudPart.OwnMeter, r)
        || PhoneFurnitureBox is { Size.X: > 0f } strip && strip.Intersects(r) || LabConsoleBox is { Size.X: > 0f } console && console.Intersects(r)
        || UnderTalks(r);

    /// <summary>The small talk of a quest and the npc talk at the upper edge stand where the help would: the help takes another place,
    /// as it does for a card, and a talk is not covered by it.</summary>
    bool UnderTalks(Rect2 r)
    {
        if (SmallTalkBox is { Size.X: > 0f } small && small.Intersects(r)) return true;
        foreach (var box in sideTalkBoxes) if (box.Size.X > 0f && box.Intersects(r)) return true;
        return false;
    }

    /// <summary>A fight meter is drawn over the help, which would be there and not be read.</summary>
    bool UnderMeter(TouchHudPart part, Rect2 r) => TouchPlaceBox(part).Intersects(r) && MovieDialog.IsViewShown(TouchPartMovie(part));

    /// <summary>The notice buttons and the server's standing lines are drawn over the help.</summary>
    bool UnderNotices(Rect2 r) => NoticeButtonsBox is { Size.X: > 0f } notices && notices.Intersects(r) || UnderServerLines(r);

    bool TouchHelpFree(Rect2 r)
    {
        if (TouchHelpUnder(r) || UnderNotices(r) || UnderPhoneParts(r)) return false;
        for (var part = TouchHudPart.StatBar; (int)part < TouchParts; part++)
        {
            // a cast is short, the kill combo is a fight's, and an entrance is measured before it shows: their places are kept while they show nothing
            if (part is not (TouchHudPart.CastBar or TouchHudPart.KillCount or TouchHudPart.EventEntrance) && TouchPlaceBox(part).Intersects(r) && MovieDialog.IsViewShown(TouchPartMovie(part))) return false;
        }
        return !UnderTouchButtons(r);
    }

    /// <summary>The outermost icon of the bottom row has the compact menu's button in its place: it is the last of the icons above,
    /// and the button looks like it.</summary>
    void MoveTouchOuterIcon(MovieDialog m, AsContainer inside, int above)
    {
        foreach (ref var n in CollectionsMarshal.AsSpan(touchNudges))
        {
            if (n.In != inside || n.Part != TouchHudPart.MenuRow || n.Number != 0) continue;
            (n.Part, n.Number) = (TouchHudPart.MenuIcons, above);
            touchMenuAt = new Vector2((float)n.Button.Matrix.Tx, (float)n.Button.Matrix.Ty);
            touchMenuLayer = n.Object.InstanceName;     // an entry has its picture's name
            touchMenuWords = m == gameMenuMovie && gameMenu.Native is GameMenuHost own ? own.CaptionOf(n.Object) : (m.Host.Get(n.Object, "tag") as AsTextField)?.text;
            return;
        }
    }

    /// <summary>Where a guide's arrow to a menu entry points while the menu is folded: the menu's icon, in stage units.</summary>
    (double X, double Y)? TouchFoldedMenuPos() => touchUp && touchOpen != TouchOpen.Menu && touchMenuBox.Size.X > 0f
        ? (touchMenuBox.GetCenter().X / u, touchMenuBox.Position.Y / u) : null;

    /// <summary>What the arrow at the folded menu says to a finger. The client has it in no language: its text is about a mouse. Ours
    /// stands in where it is translated, and in English.</summary>
    string TouchMenuWords()
    {
        const string Key = "$s_ms2godot_guide_tap_menu";
        string own = guideEvent?.Host?.Player?.Translate?.Invoke(Key) ?? "", english = Ms2.Formats.World.GameStrings.OwnFlashText[Key];
        return own != Key && (own != english || assets.Language == "en") ? own : "";
    }

    /// <summary>The touch controls are up, or pause (a text is typed, a chapter's page or a scene is in front), in a layout that puts
    /// parts of the HUD away: they stay away until a key or a pad takes over.</summary>
    bool TouchHudFolds() => (touchUp || TouchPlays) && (touchLayout.IsCompact || TouchHudPlaces.IsPhone(touchLayout));

    /// <summary>A guide's arrow points at nothing the player can see: a movie that is put away (the menu's own arrows go to its
    /// icon instead, which goes with the controls while a text is typed), or the help for a keyboard.</summary>
    bool TouchGuideTargetAway(Ms2.Ui.Guide.GuideDialogArrow arrow)
    {
        if (PhoneWindows.HasScreen && GuideArrowWindow(arrow) is var target && (target == null || PhoneWindows.Front?.Host?.Controller != target)) return true;
        if (!TouchHudFolds()) return false;
        if (string.Equals(arrow.DialogName, "GameMenuDialog", StringComparison.OrdinalIgnoreCase)) return !touchUp;
        if (arrow.ChildPath is { Count: > 0 } path && path[path.Count - 1] == "m_keyboardGuideButton") return true;
        if (touchFolded.Count == 0 || GuideArrowWindow(arrow) is not { } dialog) return false;
        foreach (var m in touchFolded)
            if (IsInstanceValid(m) && m.Folded && m.Host?.Controller == dialog) return true;
        return false;
    }

    bool touchAssigning, touchBarReaches;   // a window with things for the slots is open; the original bar would lie on a skill button
    double touchBarLook;

    /// <summary>The original bar of slots comes with the skill window and the bag. On a phone it stays away where it reaches a round
    /// button of a skill (a large interface, or the buttons moved in by a camera): those are the slots then. The dodge and the use button
    /// take no skill, and the bar may lie on them while the window is open. Without it a drag off the round button empties a slot (<see cref="TouchAct.SlotOff"/>).</summary>
    bool TouchBarWanted(double delta)
    {
        bool open = SlotsTakeDrags, drags = BarTakesDrags, now = open && !touchAssigning;
        touchAssigning = touchReader.Arranging = open;
        if (!drags) touchReader.KeepOn(0f, 0f, 0f, 0f);
        if (!touchLayout.IsCompact) return open;
        if (!drags) return false;
        if (now || (touchBarLook -= delta) <= 0)
        {
            touchBarLook = .25;     // it may be folded out, or the window may change its size
            var r = playerInfo?.SkillBar is AsDisplayObject bar && playerInfoMovie != null ? TouchRect(playerInfoMovie, bar) : default;
            touchBarReaches = r.Size != Vector2.Zero && touchLayout.ReachesSlots(r.Position.X, r.Position.Y, r.Size.X, r.Size.Y);
            if (touchBarReaches) r = default;
            touchReader.KeepOn(r.Position.X, r.Position.Y, r.Size.X, r.Size.Y);
        }
        return !touchBarReaches;
    }

    /// <summary>The place in the bar of slots a drag out of a window ends on: the round button under it, on the page that shows.</summary>
    string TouchDropSlot()
    {
        if (!touchUp || !touchLayout.IsCompact) return null;
        var at = As3View.FingerMouse ?? GetViewport().GetMousePosition();
        return touchLayout.Hit(at.X, at.Y) is >= TouchButton.Slot1 and <= TouchButton.Slot8 and var b
            && touchLayout.SlotOf((int)b, touchReader.Page) is >= 0 and var slot ? MainPlayerInfoController.SlotNameOf(slot) : null;
    }
}
