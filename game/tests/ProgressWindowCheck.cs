using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Formats.Options;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>
/// Display check (res://tests/progress_window.tscn; args after `--`: --window NAME[,NAME...], --window-ui=classic|native, --phone (over the HUD of a phone), --hand right|left (the hand that holds it, and its touch buttons full of skills), --cost (only what an opening costs: ten opens and what each leaves behind, a long list also scrolled for a minute), --frames N (whole frames of both forms in turn, <see cref="ProgressDriver.WholeFrames"/>), --beside (only the
/// movie's walk, in both forms, each picture compared), --sizes (only a window size, the full screen and a UI size changed while it is open), --size WxH, --interface PERCENT (the option of that name, 80 to 120),
/// --text PERCENT, --scale PERCENT (the size of the UI), --names A,B (the couple of the wedding windows), --shot-dir DIR; for a phone the density and the safe edges come from MS2_TOUCH_DPI and MS2_TOUCH_SAFE): a window of the
/// player's progress in a HudScene without a session, over state of the check's own, taken through its states with real presses: what is
/// sent and how often, that it rests, the option "Original windows" and closing and opening in one frame. The page of a phone is measured
/// (<see cref="PhoneMeasure"/>). A window is a <see cref="ProgressCase"/>. Quits with 0 when all of it holds.
/// </summary>
public partial class ProgressWindowCheck : Node
{
    public static bool CostOnly => OS.GetCmdlineUserArgs().Contains("--cost");
    public static bool Beside => OS.GetCmdlineUserArgs().Contains("--beside");
    public static bool Sizes => OS.GetCmdlineUserArgs().Contains("--sizes");
    /// <summary>Only the states and the presses, for one more language or size: what the window costs, that it rests and the change of its form are another run's.</summary>
    public static bool Looks => OS.GetCmdlineUserArgs().Contains("--looks");
    public static bool Phone => OS.GetCmdlineUserArgs().Contains("--phone");
    public static string Arg(string name) => OS.GetCmdlineUserArgs().SkipWhile(a => a != name).Skip(1).FirstOrDefault();

    public override void _Ready()
    {
        var size = Phone ? new Vector2I(3120, 1440) : new Vector2I(1280, 900);
        if (Arg("--size")?.Split('x') is [var w, var h]) size = new Vector2I(int.Parse(w), int.Parse(h));
        Settings.TextSize = int.Parse(Arg("--text") ?? "100");
        Settings.UiScale = int.Parse(Arg("--scale") ?? "100");     // not the size a run before this one kept
        // the option "interface size", 80 to 120: the less, the larger the windows
        if (Arg("--interface") is { } option) UiScale.SetOptionScale(int.Parse(option) / 100f);
        Ui.Native.LetterLine.AsTheMovies = !Phone;   // the windows are compared with the movies, which lower a line with a letter of another font
        PhoneHud();
        ScreenMode.ApplyRequest(new WindowRequest(false, false, size.X, size.Y));
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new ProgressDriver { Name = "ProgressDriver", Wanted = size });
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

/// <summary>One window of the check.</summary>
public abstract class ProgressCase
{
    public ProgressDriver D;
    /// <summary>The HudScene's fields of its dialog and its controller.</summary>
    public abstract string MovieField { get; }
    public abstract string ControllerField { get; }
    public virtual UiController Controller => D.Field<UiController>(ControllerField);
    public virtual MovieDialog Movie => D.Field<MovieDialog>(MovieField);
    public abstract Type Page { get; }
    public virtual bool IsOpen => Controller is { IsClosed: false };
    /// <summary>The state of the check's own, made once before the first open, so that it is no part of what an open costs.</summary>
    public abstract void Prepare();
    public abstract void Open();
    /// <summary>What moves in the window begins, for the measuring of whole frames.</summary>
    public virtual void Begin() { }
    /// <summary>Takes away what <see cref="Prepare"/> made for this window only, once it is closed: the next window is not to find it.</summary>
    public virtual void PutBack() { }
    /// <summary>Opens it once more with what it showed, where an opening makes something new.</summary>
    public virtual void OpenAgain() => Open();
    /// <summary>What was sent since <see cref="ProgressDriver.Sent"/> was emptied goes there.</summary>
    public virtual void Listen() { }
    /// <summary>Pictures of the states that the movie shows too: no presses, only what the controller's callbacks do.</summary>
    public abstract Task Pictures();
    public abstract Task Mouse(PlacedWindow window);
    public abstract Task Fingers(PhoneWindow page);
    /// <summary>The place of the PC window over which a light runs all the time, if it has one: it is not compared with the movie.</summary>
    public virtual Rect2? Light => null;
    /// <summary>Texts of the window that the movie breaks one word early: it measures them in whole pixels, which are large in a small window.</summary>
    public virtual IEnumerable<Rect2> EarlyBreaks => Array.Empty<Rect2>();
    /// <summary>Places where the window tells what the movie leaves out at this moment: they are not compared.</summary>
    public virtual IEnumerable<Rect2> OwnParts => Array.Empty<Rect2>();
    /// <summary>What shows through the window from behind it and moves by itself, in the window's units.</summary>
    public virtual IEnumerable<Rect2> Behind => Array.Empty<Rect2>();
    /// <summary>The movie begins anew when it takes over from the window (a chosen level, an open box), so the two are compared as they open.</summary>
    public virtual bool Anew => false;
    /// <summary>A text every form of the window shows; without it in the data the version has no such window to compare. Null: not asked.</summary>
    public virtual string OwnWord => null;
    /// <summary>A long list of the window, moved to this part of its way (0 to 1); null: it has none worth a minute.</summary>
    public virtual Action<double> Roll => null;
    /// <summary>What the PC window covers, where it takes the mouse nowhere and so names no size.</summary>
    public virtual Vector2? Covers => null;
    /// <summary>The part of the screen a phone's page has when it is not the whole of it.</summary>
    public virtual Rect2? Card => null;
    /// <summary>Where what it draws begins, for a window that also draws outside itself.</summary>
    public virtual Vector2 CoversFrom => Vector2.Zero;
    /// <summary>The place of the PC window that looks unlike the movie on purpose, if there is one.</summary>
    public virtual Rect2? Unlike => null;
    /// <summary>The PC window's buttons with a text of their own language: the longest line leaves some of them free at both sides.</summary>
    public virtual IEnumerable<int> Labelled => [];
    /// <summary>Texts that the PC window shows whole and the movie cuts off.</summary>
    public virtual IEnumerable<Rect2> CutTexts => [];

    /// <summary>What the measure of a phone's page asks of windows made of columns, and this one, panels beside the character, does otherwise.</summary>
    public virtual System.Text.RegularExpressions.Regex Beside => null;
    /// <summary>How far one square of the picture may be off the movie's, and how many may be a little off.</summary>
    public virtual (double Far, int NearMost) Likeness => (20, 12);
    /// <summary>Holds the times of the window that run by themselves, and lets them go on: what still draws while they stand works for nothing.
    /// False for a window without such times.</summary>
    public virtual bool HoldTimes(bool hold) => false;
    /// <summary>Holds a light of the original that never ends and moves with the window's frames. False for a window without one.</summary>
    public virtual bool HoldLight(bool hold) => false;
    /// <summary>Lets the window wait for an answer, or no longer: meanwhile it keeps its form. False for a window that never waits so.</summary>
    public virtual bool Waits(bool on) => false;
    /// <summary>What the controller asks the server for whenever its window is made, so also when the option changes it.</summary>
    public virtual bool AsksWhenMade(object sent) => false;
    /// <summary>The window opens as its last walk left it, so the compared walks need others before them.</summary>
    public virtual bool Remembers => true;
    /// <summary>How long the movie takes, taking the window over, until it shows what stood there.</summary>
    public virtual double Settles => 1.2;
    /// <summary>How far the original's own place takes the window's frame past the right edge of the screen.</summary>
    public virtual float PastRight => 0;
    /// <summary>Where the mouse rests beside the window, as parts of the screen, when the lower right corner shows a tooltip over it.</summary>
    public virtual Vector2 Rest => Vector2.One;
    /// <summary>Off: a phone has no page for it, only the window's own drawing, larger than the movie's.</summary>
    public virtual bool Paged => true;
    /// <summary>Off: Escape passes it by, as a window of the display or one that stays until its time is over.</summary>
    public virtual bool EscapeCloses => true;
    /// <summary>Where the window's left upper corner lies in the movie, if that is as large as the whole stage.</summary>
    public virtual Vector2 MovieCorner => Vector2.Zero;
    /// <summary>On this screen the movie runs over the edge where the own window is made smaller, so the two are not the same picture.</summary>
    public virtual bool MovieRunsOut => false;

    /// <summary>It opens in the middle by what it shows. The movie counts parts it hides, and opens beside it.</summary>
    public virtual bool OwnMiddle => false;
    /// <summary>What a frame of an opening after the first may allocate on the game's thread (KB).</summary>
    public virtual long MostOfAnOpening => ProgressDriver.MostOfAFrame;
    /// <summary>The sheets of pictures that only what it shows can tell of: the first opening reads them when it draws.</summary>
    public virtual int SheetsOfItsData => 0;
    /// <summary>Boxes of the window with one line of text on an even ground, which has to stand as high as the movie's.</summary>
    public virtual IEnumerable<Rect2> SameHeight(string step) => [];
    /// <summary>With <see cref="OwnMiddle"/>: the middle from top to bottom too, not only across.</summary>
    public virtual bool OwnHeight => true;
    /// <summary>The window's box reaches over the edge of the screen, as the original's does: what it shows is inside.</summary>
    public virtual bool OverEdge => false;
    /// <summary>The most methods its first open of a run may compile on the main thread: a few for a window that comes up by itself in a fight.</summary>
    public virtual int MostCompiled => int.MaxValue;
}

public partial class ProgressDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    public Vector2I Wanted;
    /// <summary>The files are the global version's.</summary>
    public bool GlobalData => Field<UiModel>("hudModel").Tables.DungeonRooms.RoomList.Any(static r => r.IsGlobal);
    public readonly List<object> Sent = new();
    readonly List<string> fails = new();
    string shotDir;
    int shot;
    public HudScene Hud;
    ProgressCase it;
    string windowName;

    static ProgressCase CaseOf(string name) => name switch
    {
        "achieve" => new AchieveCase(),
        "daily" => new DailyCase(),
        "adventure" => new AdventureCase(),
        "ability" => new AbilityCase(),
        "mastery" => new MasteryCase(),
        "guide" => new GuideCase(),
        "learning" => new LearningCase(),
        "package" => new PackageCase(),
        "dictionary" => new DictionaryCase(),
        "fishing" => new FishingCase(),
        "pets" => new PetCase(),
        "otherpet" => new OtherPetCase(),
        "lock" => new LockCase(),
        "treasure" => new TreasureCase(),
        "jobchange" => new JobChangeCase(),
        "gamble" => new GambleCase(),
        "changejob" => new ChangeJobCase(), "cartoon" => new CartoonCase(),
        "instrument" => new InstrumentCase(),
        "playhelp" => new PlayHelpCase(),
        "watch" => new WatchCase(),
        "survivalwatch" => new SurvivalWatchCase(),
        "arena" => new ArenaCase(),
        "rankduel" => new RankDuelCase(),
        "duelresult" => new DuelResultCase(),
        "pvpranking" => new PvpRankingCase(), "pvpresult" => new PvpResultCase(), "teamscore" => new PvpTeamScoreCase(), "teamresult" => new PvpTeamResultCase(), "guildresult" => new PvpGuildResultCase(), "guildteam" => new PvpGuildTeamCase(), "worldchampion" => new WorldChampionCase(),
        "lobby" => new SurvivalLobbyCase(),
        "result" => new SurvivalResultCase(),
        "attend" => new AttendCase(),
        "club" => new ClubCase(),
        "wed-couple" => new WedCoupleCase(),
        "wed-history" => new WedHistoryCase(),
        "wed-halls" => new WedHallsCase(),
        "wed-card" => new WedCardCase(),
        "wed-guests" => new WedGuestsCase(),
        "wed-booking" => new WedBookingCase(),
        "alliance" => new AllianceCase(),
        "market" => new MarketCase(),
        "bill" => new BillCase(),
        "cash" => new CashCase(),
        "homeinfo" => new HomeInfoCase(),
        "homemenu" => new HomeMenuCase(),
        "housepoints" => new HousingPointCase(),
        "buildkeys" => new BuildKeysCase(),
        "cubebill" => new CubeBillCase(),
        "palette" => new PaletteCase(),
        "vip" => new VipCase(),
        "vipgoods" => new VipGoodsCase(),
        "limited" => new LimitedOfferCase(),
        "salons" => new SalonsCase(),
        "offer" => new OfferCase(),
        "offerbill" => new SmartBillCase(),
        "service" => new ServiceBillCase(),
        "exit" => new SalonExitCase(),
        "salon" => new SalonCase(),
        "salon-extras" => new SalonExtrasCase(),
        "wardrobe" => new WardrobeCase(),
        "emotes" => new EmotesAloneCase(),
        "couple" => new EmotesForTwoCase(),
        "emoticon" => new EmoticonCase(),
        "symbol" => new SymbolCase(),
        "superchat" => new SuperChatCase(),
        "chattab" => new ChatTabCase(),
        "loot" => new LootCase(),
        "preset" => new PresetCase(),
        "petuse" => new PetUseCase(),
        "skillset" => new SkillSetCase(),
        "preview" => new PreviewCase(),
        "wanted" => new WantedBoardCase(),
        "damagecount" => new DamageCountCase(),
        "serverwindow" => new ServerWindowCase(),
        "rates" => new RatesWindowCase(),
        _ => throw new ArgumentException("no such window: " + name),
    };

    public void Check(bool ok, string what)
    {
        if (ok) return;
        fails.Add(what);
        GD.Print("progress window FAIL: " + what);
    }
    public void Once<T>(string what) { Check(Sent.Count == 1 && Sent[0] is T, $"{what}: sent {string.Join("; ", Sent)}"); Sent.Clear(); }
    public void Nothing(string what) { Check(Sent.Count == 0, $"{what}: sent {string.Join("; ", Sent)}"); Sent.Clear(); }

    public async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    public async Task Seconds(double s) => await ToSignal(GetTree().CreateTimer(s), SceneTreeTimer.SignalName.Timeout);
    public T Field<T>(string name) where T : class => typeof(HudScene).GetField(name, Private | BindingFlags.Static)?.GetValue(Hud) as T;
    public void Set(string name, object value) => typeof(HudScene).GetField(name, Private | BindingFlags.Static)!.SetValue(Hud, value);
    public object Call(string name, params object[] args) => typeof(HudScene).GetMethod(name, Private)!.Invoke(Hud, args);

    public MovieDialog Movie => it.Movie;
    public UiController Controller => it.Controller;
    public Node Canvas => Movie?.View?.Native as Node;
    public PlacedWindow Window => (Movie?.View?.Native as PlacedCanvas)?.Drawn;
    public PhoneWindow Page => (Movie?.View?.Native as PhonePageCanvas)?.Page;
    public bool Original => Movie?.View != null && Movie.View.Native == null;

    // ---- the mouse, the finger and the keys

    Vector2 mouse;
    public async Task Move(Vector2 at)
    {
        GetViewport().WarpMouse(at);
        Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at, Relative = at - mouse });
        mouse = at;
        await Frames(2);
    }
    public void Button(bool down, MouseButton b = MouseButton.Left, bool shift = false) => Input.ParseInputEvent(new InputEventMouseButton
    {
        Position = mouse, GlobalPosition = mouse, ButtonIndex = b, Pressed = down, ShiftPressed = shift, ButtonMask = down ? b == MouseButton.Left ? MouseButtonMask.Left : MouseButtonMask.Right : 0,
    });
    /// <summary>How large the window's own unit is on the screen.</summary>
    public float Drawn => At(1, 0).X - At(0, 0).X;
    public Vector2 At(double x, double y)
    {
        var e = (AsDisplayObject)Movie.Host.Entity;
        var corner = Original ? it.MovieCorner : default;
        return Movie.View.GetGlobalTransformWithCanvas() * new Vector2((float)(e.x + (corner.X + x) * e.scaleX), (float)(e.y + (corner.Y + y) * e.scaleY));
    }
    /// <summary>The movie at a place of the window, whose parts stand where the own window has them.</summary>
    public async Task On(double x, double y, bool press = false)
    {
        await Move(At(x, y));
        if (!press) return;
        Button(true); await Frames(2); Button(false); await Frames(2);
    }
    /// <summary>Holds a place of the window and moves it by so many pixels.</summary>
    public async Task Pull(double x, double y, float byX, float byY)
    {
        await Move(At(x, y));
        Button(true);
        for (int i = 0; i < 4; i++) await Move(mouse + new Vector2(byX, byY) / 4);
        Button(false);
        await Frames(2);
    }
    /// <summary>One step of the wheel under the mouse.</summary>
    public async Task Roll(bool down) { var b = down ? MouseButton.WheelDown : MouseButton.WheelUp; Button(true, b); await Frames(1); Button(false, b); await Frames(2); }
    public async Task RightPress() { Button(true, MouseButton.Right); await Frames(2); Button(false, MouseButton.Right); await Frames(2); }
    public Task Aside()
    {
        var end = GetViewport().GetVisibleRect().End;
        // beside a phone's panel, which stands over the experience bar and its tooltip
        return Move(Page != null ? new Vector2(1, end.Y * 0.3f) : end * it.Rest - Vector2.One);
    }

    /// <summary>The brightest a part of the window is on the screen, 0 to 1.</summary>
    public async Task<float> Brightest(double x, double y, double right, double bottom)
    {
        Vector2I from = (Vector2I)At(x, y).Round(), to = (Vector2I)At(right, bottom).Floor();
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        float most = 0;
        for (int py = from.Y; py < to.Y; py++)
            for (int px = from.X; px < Math.Max(to.X, from.X + 1); px++) most = Math.Max(most, image.GetPixel(px, py).V);
        return most;
    }

    /// <summary>Halfway between the first and the last row of a part of the window that has dark letters, as a share of its height; below 0 without any.</summary>
    public async Task<float> LettersMiddle(double x, double y, double right, double bottom)
    {
        Vector2I from = (Vector2I)At(x, y).Round(), to = (Vector2I)At(right, bottom).Floor();
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        int first = -1, last = -1;
        for (int py = from.Y; py < to.Y; py++)
            for (int px = from.X; px < to.X; px++)
                if (image.GetPixel(px, py).V < 0.6f) { if (first < 0) first = py; last = py; break; }
        return first < 0 ? -1 : ((first + last + 1) / 2f - from.Y) / (to.Y - from.Y);
    }

    /// <summary>What of a part of the window has such a colour: the box round it in the window's units, empty when nothing has.</summary>
    public async Task<Rect2> Ink(double x, double y, double right, double bottom, Func<Color, bool> such)
    {
        Vector2I from = (Vector2I)At(x, y).Round(), to = (Vector2I)At(right, bottom).Floor(), low = to, high = from;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        for (int py = from.Y; py < to.Y; py++)
            for (int px = from.X; px < to.X; px++)
                if (such(image.GetPixel(px, py))) (low, high) = (low.Min(new Vector2I(px, py)), high.Max(new Vector2I(px + 1, py + 1)));
        return high.X <= low.X ? default : new Rect2((Vector2)low / Drawn, (Vector2)(high - low) / Drawn);
    }

    /// <summary>The mouse goes to a place of the window.</summary>
    public async Task<bool> Over(int part, int index = 0)
    {
        if (Window?.PlaceOf(new PlaceHit(part, index)) is not { } p) { Check(false, $"the place {part}, {index} is not there"); return false; }
        var list = p.List >= 0 ? Window.Lists[p.List] : null;
        double top = list != null ? Math.Max(p.Y, list.Y) : p.Y, bottom = list != null ? Math.Min(p.Bottom, list.Y + list.Height) : p.Bottom;
        await Move(At(p.X + p.Width / 2, (top + bottom) / 2));
        return true;
    }
    public async Task Click(Enum part, int index = 0, int times = 1, bool shift = false, MouseButton button = MouseButton.Left)
    {
        if (!await Over(Convert.ToInt32(part), index)) return;
        for (int i = 0; i < times; i++) { Button(true, button, shift); await Frames(2); Button(false, button, shift); await Frames(2); }
    }

    /// <summary>Holds a part and moves it by so many pixels.</summary>
    public async Task Drag(Enum part, float byX, float byY)
    {
        if (!await Over(Convert.ToInt32(part))) return;
        Button(true);
        for (int i = 0; i < 4; i++) await Move(mouse + new Vector2(byX, byY) / 4);
        Button(false);
        await Frames(2);
    }

    /// <summary>The right button held while the mouse goes so many pixels.</summary>
    public async Task RightDrag(float byX, float byY)
    {
        Button(true, MouseButton.Right);
        for (int i = 0; i < 4; i++) await Move(mouse + new Vector2(byX, byY) / 4);
        Button(false, MouseButton.Right);
        await Frames(2);
    }

    /// <summary>A finger that goes sideways over a part.</summary>
    public async Task Swipe(PhoneArea area, string name, float byX)
    {
        Page.Settle();
        if (area.Find(name) is not { } p) { Check(false, name + " is not there"); return; }
        var scale = GetWindow().GetFinalTransform().AffineInverse();
        var from = new Vector2(p.Box.X + p.Box.W / 2f, p.Box.Y + p.Box.H / 2f);
        await Move(scale * from);
        Button(true);
        for (int i = 1; i <= 10; i++) await Move(scale * (from + new Vector2(byX * i / 10, 0)));
        Button(false);
        await Frames(2);
    }

    /// <summary>Presses a part of the page where it stands on the screen.</summary>
    public async Task Tap(PhoneArea area, string name, int times = 1)
    {
        var win = Page;
        win.Settle();
        if (area.Find(name) is not { } p) { Check(false, $"{name} is not there: {string.Join(", ", area.Parts.Concat(area.List?.Parts ?? []).Select(q => q.Name).Take(40))}"); return; }
        bool swipes = !area.Parts.Contains(p);
        if (swipes) { area.List.Show(p); win.Mark(area); win.Settle(); p = area.Find(name); }
        var b = swipes ? p.Box.Moved(area.List.View.X, area.List.View.Y - area.List.Scroll.Offset) : p.Box;
        await Move(GetWindow().GetFinalTransform().AffineInverse() * new Vector2(b.X + b.W / 2f, b.Y + b.H / 2f));
        for (int i = 0; i < times; i++) { Button(true); await Frames(2); Button(false); await Frames(2); }
        await Seconds(0.45);        // the next tap there is not a second one
    }
    /// <summary>A finger that goes up over the area's list.</summary>
    public async Task Swipe(PhoneArea area, int pixels)
    {
        var v = area.List.View;
        var from = new Vector2(v.X + v.W / 3f, v.Y + v.H * 0.8f);
        var scale = GetWindow().GetFinalTransform().AffineInverse();
        await Move(scale * from);
        Button(true);
        for (int i = 1; i <= 10; i++) await Move(scale * (from - new Vector2(0, pixels * i / 10f)));
        Button(false);
        await Seconds(1);
    }

    public async Task Press(Key key, long unicode = 0)
    {
        foreach (bool down in new[] { true, false })
        {
            Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Unicode = down ? unicode : 0, Pressed = down });
            await Frames(1);
        }
    }
    public async Task Type(string text) { foreach (char ch in text) await Press((Key)char.ToUpperInvariant(ch), ch); }

    // ---- the pictures

    /// <summary>The newest picture.</summary>
    Image last;
    (double X, double Y, double Scale) stood;

    public async Task Look(string name, bool measure = true, bool aside = true)
    {
        if (aside) await Aside();
        if (Page != null && MouseCursorLayer.Instance is { } pointer) pointer.Visible = false;      // fingers have none
        // what is measured has to say what is drawn: no second passes between the two
        bool held = Page != null && measure && it.HoldTimes(true);
        try { await Pictured(name, measure); }
        finally { if (held) it.HoldTimes(false); }
    }

    async Task Pictured(string name, bool measure)
    {
        await Seconds(0.4);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var image = GetViewport().GetTexture().GetImage();
        if (walk == null) last?.Dispose();
        last = walk == null ? image : null;
        string form = Page != null ? "phone" : Original ? "movie" : "own";
        if (Page == null && Movie?.Host.Entity is AsDisplayObject e && (e.x, e.y, e.scaleX) is var place && place != stood)
        {
            stood = place;
            GD.Print($"   {name}: the {(Original ? "movie" : "own window")} stands at {e.x:0.##}, {e.y:0.##} by {e.scaleX:0.####} and is {e.width:0.##} x {e.height:0.##}");
        }
        if (shotDir != null) image.SavePng(Path.Combine(shotDir, $"{windowName}-{form}-{++shot:00}-{name}.png"));
        if (Page == null && Movie?.View.Native is PlacedCanvas canvas)
            foreach (int part in it.Labelled)
                foreach (var (free, wide) in canvas.FreeBeside(part))
                    Check(free > Math.Max(4, wide * 0.06) - 0.1, $"{name}: a long line leaves {free:0.#} of the {wide:0} units of button {part} free at each side");
        if (walk != null)
        {
            walk[name] = [image, .. judged ? await Later(4) : []];
            (early[name], ownParts[name]) = (it.EarlyBreaks.ToList(), it.OwnParts.ToList());
        }
        if (Page is not { } page || !measure) return;
        if (page is PhoneCardWindow) image = await OnPlainGround();
        var set = ((PhonePageCanvas)Movie.View.Native).Set;
        var c = PhoneMeasure.Of(page, set.Ink, set.Art, image);
        GD.Print($"   {name}: {c.Buttons} buttons, {c.Texts} texts, {c.Pictures} pictures, {c.Rows} rows, {c.Faults.Count} faults");
        // a window whose texts this data does not have shows their keys, as the movie does
        bool wordless = it.OwnWord is { } own && Field<UiAssets>("assets").Str(own).StartsWith('$');
        foreach (var f in c.Faults.Where(f => !(wordless && f.EndsWith("is a key or markup, not a text"))).Where(f => (page.Note.Hidden || !f.Contains("something of it shows")) && it.Beside?.IsMatch(f) != true).Take(12)) Check(false, $"{name}: {f}");
        if (it.Beside != null) foreach (var f in LobbyWindowsDriver.PressFaults(page).Where(f => f != "nothing can be pressed" || !it.Beside.IsMatch(f))) Check(false, $"{name}: {f}");
    }

    /// <summary>The screen with nothing but the card: the game shows through a card, and its edges are not the card's.</summary>
    async Task<Image> OnPlainGround()
    {
        var ground = new ColorRect { Color = new Color(0.36f, 0.4f, 0.38f), Position = new Vector2(-10000, -10000), Size = new Vector2(30000, 30000), MouseFilter = Control.MouseFilterEnum.Ignore };
        Movie.View.AddChild(ground);
        Movie.View.MoveChild(ground, 0);
        for (int i = 0; i < 2; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var image = GetViewport().GetTexture().GetImage();
        ground.Free();
        return image;
    }

    // ---- the run

    public override void _Ready()
    {
        shotDir = ProgressWindowCheck.Arg("--shot-dir");
        if (shotDir != null) Directory.CreateDirectory(shotDir);
        _ = Guarded();
    }

    async Task Guarded()
    {
        try { await Run(); }
        catch (Exception e) { Check(false, e.ToString()); }
        GD.Print("progress window: " + (fails.Count == 0 ? "OK" : $"FAIL {fails.Count}"));
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    async Task Run()
    {
        await Frames(3);
        for (int i = 0; i < 1200 && (Hud = GetTree().CurrentScene as HudScene) == null; i++) await Frames(1);
        for (int i = 0; i < 1200 && Field<UiModel>("hudModel")?.ItemSlotSources == null; i++) await Frames(1);
        await Seconds(3);
        GetViewport().Disable3D = true;
        // an npc's speech balloon behind a window's clear corner would be in one of two compared pictures only
        MovieLayerHost.Layers.SetVisible(CommonDepth.ChatBalloon, false);
        bool original = Settings.OriginalInventory;
        var touch = (Settings.TouchWindows, Settings.TouchMode, Settings.TouchLeftHanded, TouchDisplay.TestDevice);
        try
        {
            // a phone's page stands over a phone's HUD, with its round buttons, for the hand that is asked for
            if (ProgressWindowCheck.Phone) (Settings.OriginalInventory, Settings.TouchWindows, Settings.TouchMode, Settings.TouchLeftHanded, TouchDisplay.TestDevice) = (false, TouchOptions.Mode.On, TouchOptions.Mode.On, ProgressWindowCheck.Arg("--hand") == "left", true);
            if (ProgressWindowCheck.Phone)        // in the game the shared pictures of the phone's windows are made long before one is opened
            {
                PhoneUi.Prepare(Field<UiAssets>("assets"), GetWindow());
                Call("CompileBattleWindows");
                for (int i = 0; i < 6000 && PhoneUi.Working; i++) await Frames(1);
            }
            for (int i = 0; i < 6000 && HudScene.BattleCodeWorking; i++) await Frames(1);
            await PhoneHud();
            if (ProgressWindowCheck.Arg("--frames") is { } turns) { await WholeFrames(ProgressWindowCheck.Arg("--window").Split(','), int.Parse(turns)); return; }
            var since = Stopwatch.StartNew();
            foreach (var name in ProgressWindowCheck.Arg("--window").Split(','))
            {
                (windowName, shot) = (name, 0);
                GD.Print("  window " + name);
                if (ProgressWindowCheck.Phone && since.Elapsed.TotalSeconds < 7) await Seconds(7 - since.Elapsed.TotalSeconds);        // the name of the map stands over every window for a while
                try { await Walk(CaseOf(name)); }
                catch (Exception e) { Check(false, $"{name}: {e}"); }
                Controller?.CloseAtOnce();
                await Frames(3);
                it?.PutBack();
            }
        }
        finally { (Settings.OriginalInventory, (Settings.TouchWindows, Settings.TouchMode, Settings.TouchLeftHanded, TouchDisplay.TestDevice)) = (original, touch); }
    }

    async Task Walk(ProgressCase window)
    {
        it = window;
        it.D = this;
        if (ProgressWindowCheck.Beside)
        {
            if (it.OwnWord is { } word && Field<UiAssets>("assets").Str(word).StartsWith('$')) { GD.Print("   not compared: this data has no texts of the window"); return; }
            await StepByStep();
            return;
        }
        if (ProgressWindowCheck.Sizes) { await OtherSizes(); return; }
        if (ProgressWindowCheck.Looks) it.Prepare(); else await Cost();
        if (ProgressWindowCheck.CostOnly) return;
        await OpenIt();
        await Seconds(1);
        Check(ProgressWindowCheck.Phone && it.Paged ? Page != null : Settings.OriginalInventory ? Original : Window != null, "the window has the form that is chosen");
        TakesTheScreen();
        if (Page != null)
        {
            var art = ((PhonePageCanvas)Movie.View.Native).Set.Art;
            foreach (var name in art.Missing) Check(false, "no picture for " + name);
            foreach (var fault in LackingPictures.Of(art, Page.GetType().GetField("Pictures")?.GetValue(null) as string[] ?? [])) Check(false, fault);
        }
        await it.Pictures();
        if (Settings.OriginalInventory && it.Light is { } there) await Shines(there);
        if (Settings.OriginalInventory) return;
        if (Page != null) await it.Fingers(Page); else await it.Mouse(Window);
        if (ProgressWindowCheck.Looks) return;
        await Resting();
        if (Movie.View.Native is PhonePageCanvas drawn)
            foreach (string name in drawn.Set.Art.Late.Where(n => n.Contains('#'))) Check(false, $"the picture {name} is made while the window is drawn");
        if (Page == null && it.Light is { } light) await Shines(light);
        await Switch();
        await SwitchLate();
        await SameFrame();
        await Given();
    }

    /// <summary>An open window whose game changes its size stands and looks as one opened at that size.</summary>
    async Task OtherSizes()
    {
        it.Prepare();
        await OpenIt();
        await Seconds(1);
        // the first look at a list takes its "new" marks away: they are gone before the pictures, not between two of them
        Controller.CloseAtOnce();
        it.Open();
        await Seconds(1);
        Sent.Clear();
        Vector2I[] sizes = ProgressWindowCheck.Phone ? [new(2400, 1080), new(2560, 1440), new(3120, 1440)] : [new(1280, 720), new(2560, 1440), new(3840, 2160), new(1280, 900)];
        foreach (var size in sizes)
        {
            ScreenMode.ApplyRequest(new WindowRequest(false, false, size.X, size.Y));
            await Seconds(1.5);
            Check(IsOpen && GetWindow().Size == size, $"at {size} the window is open still");
            string name = $"{size.X}x{size.Y}";
            await Look(name);
            var resized = last; last = null;
            var before = await Later(3);
            // a phone's page is opened anew at another size and asks for its list again, once
            if (ProgressWindowCheck.Phone && Sent.FindIndex(it.AsksWhenMade) is >= 0 and int asked) Sent.RemoveAt(asked);
            Nothing(name);
            Controller.CloseAtOnce();
            it.OpenAgain();
            await Seconds(1.5);
            Sent.Clear();       // some windows ask the server for their list when they open
            await Look(name + "-anew");
            GD.Print($"   {name}: the window's corner is at {At(0, 0)}");
            if (Window is { } w)
            {
                Vector2 from = At(0, 0), to = At(Covered.X, Covered.Y);
                // the original's own place for the emotes, the couple emotes, the emoticons and the house window is a pixel outside
                if (it.OverEdge) InReach(w, size, name);
                else Check(from.X >= -1 && from.Y >= -1 && to.X <= size.X + it.PastRight && to.Y <= size.Y, $"{name}: the window stands at {from} to {to}");
            }
            var later = await Later(4);
            Unchanged(resized, before, last, later, name);
            resized.Dispose();
            foreach (var image in before.Concat(later)) image.Dispose();
        }
    }

    Vector2 Covered => it.Covers ?? new((float)Window.Width, (float)Window.Height);

    /// <summary>The box of the window may end past the screen; what can be pressed in it may not.</summary>
    void InReach(PlacedWindow w, Vector2I size, string step)
    {
        int seen = 0;
        for (int i = 0; i < w.Places.Count; i++)
        {
            var p = w.Places[i];
            if (p.Part is WindowPart.Body or WindowPart.Bar || p.List >= 0) continue;
            seen++;
            Vector2 from = At(p.X, p.Y), to = At(p.Right, p.Bottom);
            Check(from.X >= -1 && from.Y >= -1 && to.X <= size.X + 1 && to.Y <= size.Y + 1, $"{step}: {p.Part}.{p.Index} stands at {from} to {to}, outside the screen");
        }
        Check(seen > 0, $"{step}: nothing of the window can be pressed");
    }

    /// <summary>Both pictures are the same but for what moves by itself. Only the window's own squares count.</summary>
    void Unchanged(Image was, List<Image> before, Image now, List<Image> later, string step)
    {
        const int Side = 32;
        // letters whose raster size lies on the edge of two stand a part of a pixel apart after another way to the same size
        // (up to 5 in a square); a picture kept from the old size or a pixel's shift gives 19 and more
        const double Differs = 8;
        Rect2I all = Window is { } w ? new Rect2I((Vector2I)At(0, 0), (Vector2I)(At(Covered.X, Covered.Y) - At(0, 0))) : it.Card is { } card ? new Rect2I((Vector2I)card.Position, (Vector2I)card.Size) : new Rect2I(Page.Window.X, Page.Window.Y, Page.Window.W, Page.Window.H);
        var behind = Window == null ? [] : it.Behind.Select(r => new Rect2(At(r.Position.X, r.Position.Y), At(r.End.X, r.End.Y) - At(r.Position.X, r.Position.Y))).ToList();
        int other = 0, moving = 0, squares = 0;
        string first = "";
        for (int y = all.Position.Y; y + Side <= all.End.Y; y += Side)
            for (int x = all.Position.X; x + Side <= all.End.X; x += Side)
            {
                var part = new Rect2I(x, y, Side, Side);
                if (behind.Exists(r => r.Intersects(part))) continue;
                squares++;
                if (later.Exists(l => Off(l, now, part) > 0.5) || before.Exists(l => Off(l, was, part) > 0.5)) { moving++; continue; }
                if (Off(was, now, part) <= Differs) continue;
                if (other++ == 0) first = $"{x - all.Position.X}, {y - all.Position.Y}";
            }
        GD.Print($"   {step}, resized and opened anew: {other} of {squares} squares differ, {moving} move");
        Check(squares > 0, $"{step}: nothing of the window is compared");
        Check(other == 0, $"{step}: a resized window looks otherwise than one opened at this size, {other} squares, the first at {first}");

        static double Off(Image a, Image b, Rect2I part)
        {
            using Image p = a.GetRegion(part), q = b.GetRegion(part);
            p.Convert(Image.Format.Rgba8); q.Convert(Image.Format.Rgba8);
            byte[] m = p.GetData(), n = q.GetData();
            long sum = 0;
            for (int i = 0; i < m.Length; i++) sum += Math.Abs(m[i] - n[i]);
            return sum / (double)m.Length;
        }
    }

    public bool IsOpen => it.IsOpen;
    public async Task OpenIt()
    {
        it.Open();
        it.Listen();
        await Frames(2);
        Check(IsOpen, "it opens");
        Sent.Clear();
    }

    /// <summary>A movie's first start takes long on a busy computer: at most 20 s more until the window is there.</summary>
    async Task Made() { for (int i = 0; i < 40 && Movie?.View == null; i++) await Seconds(0.5); }

    /// <summary>Whether <see cref="ProgressCase.Pictures"/> goes through all states: the movie does, the own window has its own walk and goes along only to be compared.</summary>
    public bool WalksAlong => ProgressWindowCheck.Beside || Settings.OriginalInventory;

    /// <summary>The pictures of a walk by their names, each with some more of the same state (none for the movie).</summary>
    Dictionary<string, List<Image>> walk;
    bool judged;      // this walk's pictures are compared, not only walked for what the window remembers
    /// <summary>Where the window has <see cref="ProgressCase.EarlyBreaks"/> at each step of its walk.</summary>
    readonly Dictionary<string, List<Rect2>> early = new();
    /// <summary>The <see cref="ProgressCase.OwnParts"/> of each step.</summary>
    readonly Dictionary<string, List<Rect2>> ownParts = new();

    /// <summary>The same presses at the same places in the movie and in the window: every state has to look the same, not only the first.</summary>
    async Task StepByStep()
    {
        it.Prepare();
        var walks = new List<Dictionary<string, List<Image>>>();
        // what a window remembers from a walk (its page, its row, its last list) both have to find: the first walks are only for that,
        // two of them, as the first one starts on another page than the later ones
        for (int round = it.Remembers ? 0 : 2; round < 4; round++)
        {
            bool original = round < 3;
            Settings.OriginalInventory = original;
            Call("ShowNativeParts");        // a window another one's walk left open
            shot = 0;
            judged = round >= 2;
            walk = new();
            walks.Add(walk);
            await OpenIt();
            await Seconds(1);
            await Made();
            Check(original ? Original : Window != null, "the window has the form that is chosen");
            StandAsTheMovie(original);
            await it.Pictures();
            walk = null;
            if (!original) break;
            Controller.CloseAtOnce();
            await Seconds(0.5);
        }
        foreach (var image in walks.SkipLast(2).SelectMany(w => w.Values).SelectMany(i => i)) image.Dispose();
        walks.RemoveRange(0, walks.Count - 2);
        Check(walks[0].Count > 1 && walks[0].Keys.SequenceEqual(walks[1].Keys), "both walks have the same steps");
        foreach (var (name, images) in walks[0])
            if (walks[1].TryGetValue(name, out var own)) Alike(images[0], own[0], images.Skip(1), own.Skip(1), name, early[name], ownParts[name]);
        foreach (var image in walks.SelectMany(w => w.Values).SelectMany(i => i)) image.Dispose();
    }

    /// <summary>What a frame of an opening may allocate on the game's thread at most (KB).</summary>
    internal const long MostOfAFrame = 16 * 1024;

    /// <summary>What an opening costs the game's thread: the call itself, and the longest frame of the next ones, in which the window makes
    /// its textures and draws. The machine's own speed is printed beside it: the longest frame with nothing open.</summary>
    async Task Cost()
    {
        it.Prepare();
        await Seconds(1);
        var quiet = await Longest();
        var times = new List<string>();
        var held = default((long Objects, long Nodes, double Pictures, double Heap));
        for (int i = 0; i < Openings; i++)
        {
            await Seconds(0.3);
            (int read, int unasked) = (UiAssets.AtlasMainReads, UiAssets.AtlasMainUnnamed);
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            bool early = PhoneUi.Working || HudScene.BattleCodeWorking;
            var code = Code();
            var w = Stopwatch.StartNew();
            it.Open();
            double open = w.Elapsed.TotalMilliseconds;
            long made = (GC.GetAllocatedBytesForCurrentThread() - bytes) / 1024;
            var opened = Code();
            var next = await Longest();
            var drawn = Code();
            times.Add(FormattableString.Invariant($"{open:0.0} ms {made} KB then {next.Ms:0.0} ms {next.KB} KB")
                + (drawn.Methods == code.Methods ? "" : FormattableString.Invariant($" (code first run: {opened.Ms - code.Ms:0.0} ms of {opened.Methods - code.Methods} methods, then {drawn.Ms - opened.Ms:0.0} ms of {drawn.Methods - opened.Methods}{(early ? ", workers busy" : "")})")));
            long most = i == 0 ? MostOfAFrame : it.MostOfAnOpening;
            Check(Original || made <= most && next.KB <= most, $"opening {i + 1} allocates {made} KB and {next.KB} KB in one frame");
            if (UiAssets.AtlasMainReads > read) GD.Print($"   opening {i + 1}: the game's thread read {UiAssets.AtlasMainReads - read} sheets of pictures itself, the last {UiAssets.AtlasMainLast}");
            Check(Original || UiAssets.AtlasMainUnnamed - unasked <= (i == 0 ? it.SheetsOfItsData : 0), $"opening {i + 1}: {UiAssets.AtlasMainUnnamed - unasked} sheets of pictures were not asked for ahead, the last {UiAssets.AtlasMainUnnamedLast}");
            if (i == 0 && !Original) Check(drawn.Methods - code.Methods <= it.MostCompiled, $"the first open compiles {drawn.Methods - code.Methods} methods on the main thread, more than {it.MostCompiled}");
            Controller.CloseAtOnce();
            await Seconds(0.2);
            if (i == 2) held = await Held();
        }
        GD.Print(FormattableString.Invariant($"   cost of opening (a frame at rest {quiet.Ms:0.0} ms): ") + string.Join(", ", times));
        var after = await Held();
        string kept = $"openings 4 to {Openings}";
        if (!Within(held, after))
        {
            // a sheet of pictures that came late comes once; what an opening leaves behind, the next ones leave again
            GD.Print("   " + Told(held, after, kept) + ": once more");
            for (int i = 3; i < Openings; i++)
            {
                it.Open();
                await Seconds(0.5);
                Controller.CloseAtOnce();
                await Seconds(0.2);
            }
            (held, after, kept) = (after, await Held(), $"{Openings - 3} openings more");
        }
        GivenBack(held, after, kept);
        await Seconds(1);
        ((closedBytes, closedMiddle), closedMemory) = (await RestBytes(), Memory());
        if (!ProgressWindowCheck.CostOnly || Original || it.Roll == null) return;
        it.Open();
        await Seconds(0.5);
        // down and up again once, so that the second way shows what stays of each
        for (int way = 0; way < 2; way++)
        {
            double worst = 0; long most = 0;
            for (var w = Stopwatch.StartNew(); w.Elapsed.TotalSeconds < 30;)
            {
                double part = w.Elapsed.TotalSeconds / 15;
                it.Roll(part < 1 ? part : Math.Max(0, 2 - part));
                long bytes = GC.GetAllocatedBytesForCurrentThread(), from = Stopwatch.GetTimestamp();
                await Frames(1);
                (worst, most) = (Math.Max(worst, Stopwatch.GetElapsedTime(from).TotalMilliseconds), Math.Max(most, GC.GetAllocatedBytesForCurrentThread() - bytes));
            }
            GD.Print(FormattableString.Invariant($"   the list for half a minute: longest frame {worst:0.0} ms, {most / 1024} KB at most"));
            if (way == 0) held = await Held();
        }
        GivenBack(held, await Held(), "the second half of a minute in the list");
        Controller.CloseAtOnce();
        await Seconds(0.2);
    }

    const int Openings = 10;

    /// <summary>What the game holds once nothing waits to be freed: engine objects, nodes, pictures and the managed heap in MB.</summary>
    async Task<(long Objects, long Nodes, double Pictures, double Heap)> Held()
    {
        for (int i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); await Seconds(0.2); }
        const double MB = 1024 * 1024;
        return ((long)Performance.GetMonitor(Performance.Monitor.ObjectCount), (long)Performance.GetMonitor(Performance.Monitor.ObjectNodeCount),
            Performance.GetMonitor(Performance.Monitor.RenderTextureMemUsed) / MB, GC.GetTotalMemory(true) / MB);
    }

    /// <summary>The field behind the window lives on, so a few objects and pictures more are not the window's.</summary>
    void GivenBack((long Objects, long Nodes, double Pictures, double Heap) was, (long Objects, long Nodes, double Pictures, double Heap) now, string what)
    {
        string told = Told(was, now, what);
        GD.Print("   " + told);
        Check(Within(was, now), told);
    }

    static string Told((long Objects, long Nodes, double Pictures, double Heap) was, (long Objects, long Nodes, double Pictures, double Heap) now, string what) =>
        FormattableString.Invariant($"{what} leave {now.Objects - was.Objects} objects, {now.Nodes - was.Nodes} nodes, {now.Pictures - was.Pictures:0.0} MB of pictures and {now.Heap - was.Heap:0.0} MB of memory");

    static bool Within((long Objects, long Nodes, double Pictures, double Heap) was, (long Objects, long Nodes, double Pictures, double Heap) now) =>
        now.Objects - was.Objects <= 200 && now.Nodes - was.Nodes <= 60 && now.Pictures - was.Pictures <= 4 && now.Heap - was.Heap <= 4;

    /// <summary>What a frame allocates and what memory the pictures take with the window closed, after it was open.</summary>
    long closedBytes, closedMiddle, closedMemory;

    static long Memory() => (long)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TextureMemUsed) / 1024;

    /// <summary>The bytes a quiet frame allocates on the game's thread, and the one in the middle of many: the game has work of its own every few frames, which at slow frames is every other one.</summary>
    async Task<(long Quiet, long Middle)> RestBytes()
    {
        var each = new long[121];
        for (int i = 0; i < each.Length; i++)
        {
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            await Frames(1);
            each[i] = GC.GetAllocatedBytesForCurrentThread() - bytes;
        }
        Array.Sort(each);
        return (each[each.Length / 4], each[each.Length / 2]);
    }

    /// <summary>The time and the bytes of an answer of a server, and the longest of the frames after it.</summary>
    public async Task Costs(string what, Action answer)
    {
        await Seconds(0.5);
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        var w = Stopwatch.StartNew();
        answer();
        double ms = w.Elapsed.TotalMilliseconds;
        long made = (GC.GetAllocatedBytesForCurrentThread() - bytes) / 1024;
        var next = await Longest();
        GD.Print(FormattableString.Invariant($"   {what}: {ms:0.0} ms {made} KB then {next.Ms:0.0} ms {next.KB} KB"));
    }

    /// <summary>What the pictures of a closed window still take.</summary>
    async Task Given()
    {
        Controller?.CloseAtOnce();
        await Seconds(1);
        GD.Print($"   pictures: {closedMemory} KB before the walk, {Memory()} KB after it with the window closed");
    }

    /// <summary>What this thread has compiled so far.</summary>
    static (double Ms, long Methods) Code() => (System.Runtime.JitInfo.GetCompilationTime(true).TotalMilliseconds, System.Runtime.JitInfo.GetCompiledMethodCount(true));

    /// <summary>The longest and the most allocating of the next frames.</summary>
    async Task<(double Ms, long KB)> Longest()
    {
        (double ms, long most) = (0, 0);
        for (int i = 0; i < 8; i++)
        {
            long bytes = GC.GetAllocatedBytesForCurrentThread(), from = Stopwatch.GetTimestamp();
            await Frames(1);
            ms = Math.Max(ms, Stopwatch.GetElapsedTime(from).TotalMilliseconds);
            most = Math.Max(most, GC.GetAllocatedBytesForCurrentThread() - bytes);
        }
        return (ms, most / 1024);
    }

    async Task Resting()
    {
        await Aside();
        for (int i = 0; i < 600 && Page is { } p && (p.Counting || !p.Note.Hidden); i++) await Frames(1);
        await Seconds(OnceEach.Waits + 1);     // the requests sent into nothing are given up by then, and each draws its button once more
        var canvas = (Node)Movie.View.Native;
        async Task<int> Drawn()
        {
            int drawn = 0;
            for (int i = 0; i < 60; i++) { await Frames(1); if ((Window?.Dirty ?? Page.Dirty) || canvas.IsProcessing()) drawn++; }
            return drawn;
        }
        bool lit = it.HoldLight(true), timed = it.HoldTimes(true);
        if (lit || timed) await Frames(5);     // what the last second wrote is drawn by then
        int still = await Drawn();
        Check(still == 0, $"{still} of 60 frames work though nothing changes");
        if (timed)
        {
            it.HoldTimes(false);
            var w = Stopwatch.StartNew();
            int runs = await Drawn();
            double seconds = w.Elapsed.TotalSeconds;
            GD.Print(FormattableString.Invariant($"   its times draw {runs} of 60 frames in {seconds:0.0} s"));
            Check(runs <= 2 * (seconds + 1), FormattableString.Invariant($"its times draw {runs} of 60 frames in {seconds:0.0} s, more than once a second"));
        }
        if (lit)
        {
            it.HoldLight(false);
            var (moving, most) = await RestBytes();
            it.HoldLight(true);
            GD.Print($"   a frame with the light allocates {moving} bytes, {closedBytes} with the window closed");
            Check(moving <= closedBytes + 64 && most <= closedMiddle + 256, $"a frame with the light allocates {moving - closedBytes} bytes more than with the window closed, every other one {most - closedMiddle}");
        }
        // a film is no rest: every frame of it hands its three planes to the engine. It is held for the window's own bytes, and has a limit of its own
        var film = canvas.GetNodeOrNull<VideoPlayerNode>("Film");
        if (film != null)
        {
            long playing = (await RestBytes()).Middle;
            GD.Print($"   a frame with the film allocates {playing} bytes, {closedMiddle} with the window closed");
            Check(playing <= closedMiddle + 2048, $"a frame with the film allocates {playing - closedMiddle} bytes more than with the window closed");
            film.Hold = true;
        }
        var (open, middle) = await RestBytes();
        if (film != null) film.Hold = false;
        if (open > closedBytes + 64 || middle > closedMiddle + 256)
        {
            // the fingers and the pictures lie between the two: what the game itself does by now shows with the window closed and open again, one right after the other
            GD.Print($"   a frame at rest allocates {open} bytes, {closedBytes} before the window was used: once more");
            if (lit) it.HoldLight(false);
            Controller.CloseAtOnce();
            await Seconds(1);
            (closedBytes, closedMiddle) = await RestBytes();
            it.Open();
            await Seconds(OnceEach.Waits + 1);
            await Aside();
            lit = it.HoldLight(true);
            film = ((Node)Movie.View.Native).GetNodeOrNull<VideoPlayerNode>("Film");
            if (film != null) film.Hold = true;
            (open, middle) = await RestBytes();
            if (film != null) film.Hold = false;
        }
        if (lit) it.HoldLight(false);
        GD.Print($"   a frame at rest allocates {open} bytes, {closedBytes} with the window closed");
        Check(open <= closedBytes + 64, $"a frame at rest allocates {open - closedBytes} bytes more than with the window closed");
        Check(middle <= closedMiddle + 256, $"every other frame at rest allocates {middle - closedMiddle} bytes more than with the window closed");
    }

    /// <summary>The light moves though the window draws nothing: pictures of its place, a tenth of a second apart, side by side in one file. The one over
    /// the points of the daily missions is there for less than a second of its 3.3.</summary>
    async Task Shines(Rect2 place)
    {
        const int Shots = 40;
        var from = At(place.Position.X, place.Position.Y).Floor();
        var part = new Rect2I((Vector2I)from, (Vector2I)(At(place.End.X, place.End.Y).Ceil() - from));
        using var strip = Image.CreateEmpty(part.Size.X * Shots, part.Size.Y, false, Image.Format.Rgba8);
        var seen = new HashSet<string>();
        int drawn = 0;
        for (int i = 0; i < Shots; i++)
        {
            await Seconds(0.1);
            if (Window is { } w && (w.Dirty || ((Node)Movie.View.Native).IsProcessing())) drawn++;
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            using var cut = image.GetRegion(part);
            cut.Convert(Image.Format.Rgba8);
            seen.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(cut.GetData())));
            strip.BlitRect(cut, new Rect2I(Vector2I.Zero, part.Size), new Vector2I(i * part.Size.X, 0));
        }
        if (shotDir != null) strip.SavePng(Path.Combine(shotDir, $"{windowName}-{(Original ? "movie" : "own")}-light.png"));
        GD.Print($"   the light: {seen.Count} different pictures of {Shots}");
        Check(seen.Count > 4, "a light runs over the sign");
        Check(drawn == 0 || it.HoldLight(false), $"the light makes the window work in {drawn} of {Shots} looks");
    }

    /// <summary>
    /// The window and the movie show the same: their pictures are compared in squares of 32 pixels. Squares that change by themselves (the
    /// lights over signs and rewards) are left out: some more pictures of the window and of the movie tell them. One square far off is a part at another
    /// place or missing, many that are a little off are a text that stands beside its place. The texts in <paramref name="aside"/> have
    /// their words on other lines than the movie's: they are judged as a whole, as the same letters are as bright on any line. Larger
    /// letters stand better in the window than in the movie, so only the usual size is judged.
    /// </summary>
    void Alike(Image movie, Image own, IEnumerable<Image> movies, IEnumerable<Image> owns, string step, IEnumerable<Rect2> aside, IEnumerable<Rect2> extra)
    {
        const double Near = 8, Whole = 1.5;
        var (far, nearMost) = it.Likeness;
        movie.Convert(Image.Format.Rgba8);
        own.Convert(Image.Format.Rgba8);
        byte[] a = movie.GetData(), b = own.GetData();
        var later = Bytes(owns);
        var played = Bytes(movies);
        static List<byte[]> Bytes(IEnumerable<Image> images) => images.Select(o => { o.Convert(Image.Format.Rgba8); return o.GetData(); }).ToList();
        int wide = own.GetWidth(), near = 0, moving = 0;
        Vector2 from = At(it.CoversFrom.X, it.CoversFrom.Y).Max(Vector2.Zero), to = At(Covered.X, Covered.Y).Min(own.GetSize());     // a window may be larger than the screen
        int Side = Math.Clamp((int)Math.Min(to.X - from.X, to.Y - from.Y) - 2, 8, 32);     // or lower than a square
        Rect2 OnScreen(Rect2 r) => new(At(r.Position.X, r.Position.Y), At(r.End.X, r.End.Y) - At(r.Position.X, r.Position.Y));
        var light = it.Light is { } l ? OnScreen(l) : default;
        List<Rect2> apart = aside.Select(OnScreen).ToList(), left = [.. apart, .. extra.Select(OnScreen)];
        if (it.Unlike is { } unlike) left.Add(OnScreen(unlike));
        left.AddRange(it.CutTexts.Select(OnScreen));
        var worst = new List<(double Off, int X, int Y)>();
        for (int y = (int)from.Y + 1; y + Side < to.Y; y += Side)
            for (int x = (int)from.X + 1; x + Side < to.X; x += Side)
            {
                if (light.Intersects(new Rect2(x, y, Side, Side)) || left.Exists(r => r.Intersects(new Rect2(x, y, Side, Side)))) continue;
                if (later.Exists(l => Off(l, b, x, y) > 0.5) || played.Exists(l => Off(l, a, x, y) > 0.5)) { moving++; continue; }
                double off = Off(a, b, x, y);
                if (off > Near) near++;
                worst.Add((off, x - (int)from.X, y - (int)from.Y));
            }
        worst.Sort((p, q) => q.Off.CompareTo(p.Off));
        string told = $"{near} of {worst.Count} squares differ by more than {Near}, {moving} more move, most at {string.Join(", ", worst.Take(5).Select(w => $"{w.X},{w.Y} by {w.Off:0.#}"))}";
        GD.Print($"   {step} beside the movie: {told}");
        if (Settings.TextSize == 100) Check(worst[0].Off <= far && near <= nearMost, $"{step}: the window does not look like the movie: {told}");

        foreach (var box in it.SameHeight(step))
        {
            var r = OnScreen(box);
            double apartBy = Height(b, r) - Height(a, r);
            Check(Math.Abs(apartBy) <= 0.75, $"{step}: the text at {box.Position} (in the picture {r}) stands {apartBy:0.##} pixels lower than the movie's");
        }

        // the middle of all that is not the ground, which is the brightness most of a row's pixels have at its edge
        double Height(byte[] p, Rect2 r)
        {
            double sum = 0, at = 0;
            for (int y = (int)r.Position.Y; y < (int)r.End.Y; y++)
            {
                int Bright(int x) { int i = (y * wide + x) * 4; return p[i] + p[i + 1] + p[i + 2]; }
                int ground = Bright((int)r.Position.X);
                for (int x = (int)r.Position.X; x < (int)r.End.X; x++)
                    if (Math.Abs(Bright(x) - ground) is > 90 and var ink) (sum, at) = (sum + ink, at + ink * (y + .5));
            }
            return sum == 0 ? double.NaN : at / sum;
        }

        foreach (var r in apart)
        {
            var seen = r.Intersection(new Rect2(from, to - from));
            if (seen.Size.Y < r.Size.Y / 2) continue;
            var (start, t, all) = ((int)seen.Position.X, (int)seen.Position.Y, 0L);
            int across = (int)seen.Size.X, down = (int)seen.Size.Y;
            for (int v = t; v < t + down; v++)
                for (int i = (v * wide + start) * 4, end = i + 4 * across; i < end; i++) all += a[i] - b[i];
            double bright = Math.Abs(all / (3.0 * across * down));
            GD.Print($"   {step}, a text on other lines at {start - (int)from.X}, {t - (int)from.Y}: {bright:0.##} brighter or darker as a whole");
            if (Settings.TextSize == 100) Check(bright <= Whole, $"{step}: a text is not the movie's: {bright:0.##} brighter or darker as a whole");
        }

        double Off(byte[] p, byte[] q, int x, int y)
        {
            long sum = 0;
            for (int v = y; v < y + Side; v++)
                for (int i = (v * wide + x) * 4, end = i + 4 * Side; i < end; i += 4)
                    sum += Math.Abs(p[i] - q[i]) + Math.Abs(p[i + 1] - q[i + 1]) + Math.Abs(p[i + 2] - q[i + 2]);
            return sum / (3.0 * Side * Side);
        }
    }

    readonly Dictionary<int, (double X, double Y)> movieStood = new();
    /// <summary>A window that opens in the middle where its movie does not (<see cref="ProgressCase.OwnMiddle"/>) is put where the movie stood, to be compared with it,
    /// after a look whether it really is in the middle. Every other window has to open where its movie does.</summary>
    /// <param name="kind">Which of several shapes the window has, or which of the openings of a walk it is where another content is another size: each has a place of its own.</param>
    public void StandAsTheMovie(bool original, int kind = 0)
    {
        if (!it.OwnMiddle || ProgressWindowCheck.Phone || Controller?.Host?.Entity is not AsDisplayObject e) return;
        if (!original && Window != null)
        {
            Vector2 middle = (At(0, 0) + At(Covered.X, Covered.Y)) / 2, screen = GetViewport().GetVisibleRect().Size / 2;
            Vector2 off = (middle - screen).Abs();
            Check(off.X <= 2 && (!it.OwnHeight || off.Y <= 2), $"the window's middle is at {middle}, the screen's at {screen}");
        }
        if (original) movieStood[kind] = (e.x + it.MovieCorner.X * e.scaleX, e.y + it.MovieCorner.Y * e.scaleY);
        else if (movieStood.TryGetValue(kind, out var at)) { Controller.Host.Set(e, "x", at.X); Controller.Host.Set(e, "y", at.Y); }
    }

    /// <summary>Some more pictures of the same state.</summary>
    async Task<List<Image>> Later(int looks)
    {
        var images = new List<Image>();
        for (int i = 0; i < looks; i++)
        {
            await Seconds(0.4);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            images.Add(GetViewport().GetTexture().GetImage());
        }
        return images;
    }

    async Task Switch()
    {
        Sent.Clear();
        Image movie = null;
        foreach (bool original in new[] { true, false })
        {
            Settings.OriginalInventory = original;
            Call("ShowNativeParts");
            await Seconds(it.Settles);
            await Made();
            Check(IsOpen && Original == original, "the option changes the open window at once");
            Sent.RemoveAll(it.AsksWhenMade);
            Nothing("the option");
            StandAsTheMovie(original);
            await Look(original ? "switched" : "switched-back");
            if (it.Anew && !ProgressWindowCheck.Phone)
            {
                Controller.CloseAtOnce();
                it.Open();
                await Seconds(1.2);
                StandAsTheMovie(original);
                await Look("anew");
            }
            if (original)
            {
                (movie, last) = (last, null);
                if (Controller.Host.Entity is { } e) GD.Print($"   the movie is centred as {Size(e, "width")} x {Size(e, "height")}");
            }
        }
        double Size(Ms2.Avm2.AsObject e, string side) => Math.Round(Ms2.Avm2.Rt.ToNumber(Controller.Host.Get(e, side)), 2);
        if (Window != null && !ProgressWindowCheck.Phone && !it.MovieRunsOut)
        {
            var later = await Later(8);
            Alike(movie, last, [], later, "the open window", it.EarlyBreaks, it.OwnParts);
            foreach (var image in later) image.Dispose();
        }
        movie.Dispose();
    }

    /// <summary>The option changes while the window waits for an answer: it takes the other form once the answer is there.</summary>
    async Task SwitchLate()
    {
        if (!it.Waits(true)) return;
        foreach (bool original in new[] { true, false })
        {
            it.Waits(true);
            Settings.OriginalInventory = original;
            Call("ShowNativeParts");
            await Seconds(1.2);
            Check(IsOpen && Original != original, "a window that waits for an answer keeps its form");
            it.Waits(false);
            await Seconds(1.2);
            Check(IsOpen && Original == original, "after the answer the window takes the chosen form");
        }
        Sent.Clear();
    }

    async Task SameFrame()
    {
        for (int i = 0; i < 3; i++)
        {
            Controller.CloseAtOnce();
            it.Open();
            Check(Movie.View.Native != null, "closed and opened in one frame it is ours still");
        }
        await Seconds(0.5);
        await Look("reopened");
        await Press(Key.Escape);
        await Seconds(0.6);
        if (!it.EscapeCloses || Controller is { AlwaysOn: true } or { NotClosable: true })
        {
            Check(IsOpen && Movie != null, "Escape leaves a window that is always on or closes by its button alone");
            Controller.CloseAtOnce();
        }
        else Check(!IsOpen && Movie == null, "Escape closes it");
    }
}

/// <summary>The trophies: a book in which a player has every trophy of the data, in turn begun, done and waiting.</summary>
sealed class AchieveCase : ProgressCase
{
    public override string MovieField => "achieveMovie";
    public override string ControllerField => "achieve";
    public override Type Page => typeof(PhoneAchieveWindow);
    AchieveController C => (AchieveController)D.Controller;

    public override void Prepare()
    {
        var order = new List<AchieveData>();
        var assets = D.Field<UiAssets>("assets");
        D.Set("offlineAchieves", AchieveShotState.Played(AchieveData.LoadAll(assets.Packs, order), order));
        TextTables.Achieves.Get(assets.Packs, assets.Language);      // a session reads them on a worker while the hud loads
    }
    public override void Open() => D.Call("OpenAchieve");
    /// <summary>The cross that empties the search, which the movie does not have; it takes some of the field's width, so a long text stands elsewhere in it.</summary>
    public override IEnumerable<Rect2> OwnParts
    {
        get
        {
            if (D.Window is AchieveWindow { View.Search.Length: > 15 })
                yield return new((float)AchieveWindow.SearchX, (float)AchieveWindow.SearchY, (float)AchieveWindow.SearchWidth, (float)AchieveWindow.SearchHeight);
            else if (D.Window is AchieveWindow { View.Search.Length: > 0 })
                yield return new((float)(AchieveWindow.GoX - AchieveWindow.CrossWidth - 2), (float)AchieveWindow.GoY, (float)AchieveWindow.CrossWidth, (float)AchieveWindow.GoHeight);
        }
    }
    public override void Listen() => C.Send = D.Sent.Add;

    /// <summary>The tab that shows most trophies, by the callback the movie and the window report it with.</summary>
    int Tab(int row)
    {
        var tabs = new List<int>();
        foreach (var t in C.Categories.GetTabs()) { tabs.Add(t.Id); foreach (var c in t.Children) if (c.IsOpen(C.Categories.EventEnabled)) tabs.Add(c.Id); }
        return tabs[row];
    }

    public override async Task Pictures()
    {
        // the server's list, which the window asks for when it opens, fills the summary
        await D.Seconds(0.5);
        C.Refresh();
        await D.Look("summary");
        if (!D.WalksAlong) return;
        // the same states as the own window's walk, for a look at both
        var (cx, cy) = AchieveWindow.ClearAt(5);
        await D.On(cx + 40, cy + 50);
        await D.Seconds(0.3);
        await D.Look("clear-tip", aside: false);
        await D.On(AchieveWindow.TabsX + 60, AchieveWindow.TabsY + 1.5 * AchieveWindow.TabHeight, true);
        await D.Seconds(6);        // the movie makes every row
        await D.Look("tab1");
        await D.On(AchieveWindow.TabsX + 60, AchieveWindow.TabsY + 3.5 * AchieveWindow.TabHeight, true);
        await D.Seconds(3);
        await D.Look("tab3");
        await D.On(AchieveWindow.ListX + 530, AchieveWindow.ListY + 20, true);
        await D.On(AchieveWindow.ListX + 563, AchieveWindow.ListY + 20, true);
        await D.Look("open");
        await D.On(AchieveWindow.ListX + 530, AchieveWindow.ListY + 20, true);
        await D.On(AchieveWindow.ListX + AchieveWindow.DetailX + 40, AchieveWindow.ListY + AchieveWindow.DetailY + 38);
        await D.Seconds(0.8);
        await D.Look("grade-tip", aside: false);
        await D.On(AchieveWindow.KindsX + 80, AchieveWindow.KindsY + 20, true);
        await D.Look("kinds");
        await D.On(AchieveWindow.BoxX + 100, AchieveWindow.BoxY + AchieveWindow.TickY + 13, true);
        await D.On(AchieveWindow.BoxX + 100, AchieveWindow.BoxY + AchieveWindow.TickY + 3 * AchieveWindow.TickStep + 13, true);
        await D.Look("kinds-one");
        await D.On(AchieveWindow.BoxX + 217, AchieveWindow.BoxY + AchieveWindow.BoxFoot(new AchieveView { Global = C.Model.Tables.Global }.KindRows.Length) + 21, true);
        await D.On(AchieveWindow.FilterX + 80, AchieveWindow.FilterY + 15, true);
        await D.Look("filters");
        await D.On(AchieveWindow.FilterX + 80, AchieveWindow.FilterY + AchieveWindow.FilterHeight + 2.5 * AchieveWindow.ChoiceHeight, true);
        await D.Seconds(3);
        await D.Look("completed");
        await D.On(AchieveWindow.FilterX + 80, AchieveWindow.FilterY + 15, true);
        await D.On(AchieveWindow.FilterX + 80, AchieveWindow.FilterY + AchieveWindow.FilterHeight + 0.5 * AchieveWindow.ChoiceHeight, true);
        await D.On(AchieveWindow.TabsX + 60, AchieveWindow.TabsY + 1.5 * AchieveWindow.TabHeight, true);
        await D.Seconds(6);
        await D.On(AchieveWindow.SearchX + 60, AchieveWindow.SearchY + 15, true);
        await D.Type(Wordy());
        await D.Press(Key.Enter);
        await D.Look("two-lines");
        await D.On(AchieveWindow.SearchX + 60, AchieveWindow.SearchY + 15, true);
        await D.Press(Key.End);
        for (int i = 0; i < AchieveView.SearchChars; i++) await D.Press(Key.Backspace);
        await D.Type("zzzz");
        await D.Press(Key.Enter);
        await D.Look("nothing");
    }

    /// <summary>The beginning of the last trophy's name, in whatever language the data is.</summary>
    static string Word(AchieveView v) => v.RowOf(v.Count - 1).Name[..2];
    /// <summary>The name of a trophy with a reward that is not done and has a long description.</summary>
    string Wordy() => C.Book.GetList(0, 0, false, false).Where(a => a.Reward is { Type: not 0 } && a.Count < a.GradeGoal(a.StartGrade)).Select(C.Row)
        .Where(r => (string)r["name"] is { Length: <= AchieveView.SearchChars }).OrderByDescending(r => Ms2.Formats.World.ReservedWords.StripTags((string)r["desc"]).Length).Select(r => (string)r["name"]).First();
    static int Part(int row, int n = 0) => row * AchieveWindow.InRow + n;

    public override async Task Mouse(PlacedWindow window)
    {
        var w = (AchieveWindow)window;
        await D.Over((int)AchieveSpot.Clear, 5);
        await D.Seconds(0.3);
        await D.Look("clear-tip", aside: false);
        await D.Click(AchieveSpot.Category, 1);
        await D.Look("tab1");
        await D.Click(AchieveSpot.Category, 3);
        await D.Look("tab3");
        // the button a server may hand over: lit it asks for its press, unlit it asks for nothing
        int pressed = 0;
        C.Many = new() { Text = Ms2.Ui.Extended.ClaimAllTrophies.Text, Ready = () => true, Press = () => pressed++ };
        await D.Frames(3);
        await D.Look("many");
        await D.Click(AchieveSpot.Many);
        D.Check(pressed == 1, "the lit button's press goes on");
        C.Many = new() { Text = Ms2.Ui.Extended.ClaimAllTrophies.Text, Ready = () => false, Press = () => pressed++ };
        await D.Frames(3);
        await D.Look("many-off", aside: false);
        await D.Click(AchieveSpot.Many);
        D.Check(pressed == 1, "the unlit button asks for nothing");
        C.Many = null;
        await D.Frames(3);
        D.Sent.Clear();
        int row = Enumerable.Range(0, w.View.Count).First(w.View.CanClaim);
        w.List.Show(row, 160); w.MarkAll();
        await D.Click(AchieveSpot.Claim, Part(row), 2);
        D.Once<object>("two presses on a reward ask once");
        await D.Look("claimed");
        await D.Click(AchieveSpot.Mark, Part(row));
        D.Once<object>("a mark is sent");
        await D.Click(AchieveSpot.Expand, Part(row));
        D.Check(w.View.IsOpen(row), "a row opens");
        await D.Look("open");
        await D.Over((int)AchieveSpot.Grade, Part(row));
        await D.Seconds(0.8);
        await D.Look("grade-tip", aside: false);
        await D.Click(AchieveSpot.Kinds);
        await D.Look("kinds");
        await D.Click(AchieveSpot.TickAll);
        D.Check(!w.View.CanSetKinds, "without a kind there is nothing to show");
        await D.Click(AchieveSpot.Ok);
        D.Check(w.View.KindsOpen, "and no way on");
        await D.Click(AchieveSpot.Tick, 2);
        await D.Look("kinds-one");
        await D.Press(Key.Escape);
        D.Check(!w.View.KindsOpen && D.IsOpen, "Escape shuts the box alone");
        await D.Click(AchieveSpot.Filter);
        await D.Look("filters");
        await D.Click(AchieveSpot.FilterRow, 2);
        D.Check(w.View.Filter == 2, "a choice of the list");
        await D.Look("completed");
        await D.Click(AchieveSpot.Filter);
        await D.Click(AchieveSpot.FilterRow, 0);
        await D.Click(AchieveSpot.Category, 1);
        await D.Frames(3);
        int all = w.View.Count;
        // the description with the most letters is not always the widest, so one that needs two lines is looked for
        string wide = Enumerable.Range(0, all).Where(w.TwoLines).Select(i => w.View.RowOf(i).Name).FirstOrDefault(n => n.Length <= AchieveView.SearchChars);
        await D.Click(AchieveSpot.Search);
        await D.Type(Word(w.View));
        await D.Press(Key.Enter);
        D.Check(w.View.Count > 0 && w.View.Count < all, $"the search finds some: {w.View.Count} of {all}");
        await D.Look("found");
        await Again(wide ?? Wordy());
        await D.Press(Key.Enter);
        if (wide != null) D.Check(Enumerable.Range(0, w.View.Count).Any(w.TwoLines), "a description of two lines");
        await D.Look("two-lines");
        await Again("zzzz");
        await D.Click(AchieveSpot.Magnifier);
        await D.Look("nothing");
        await D.Click(AchieveSpot.Cross);
        D.Check(w.View.Count == all, "the cross brings all of them back");
        w.List.Bar.MoveTo(w.List.Bar.Last); w.MarkAll();
        await D.Look("end");
        D.Sent.Clear();

        async Task Again(string word)
        {
            await D.Click(AchieveSpot.Cross);
            await D.Click(AchieveSpot.Search);
            await D.Type(word);
        }
    }

    public override async Task Fingers(PhoneWindow page)
    {
        var w = (PhoneAchieveWindow)page;
        await D.Tap(w.Tree, "category " + w.View.Nodes[1].Id);
        await D.Look("tab1");
        await D.Tap(w.Tree, "category " + w.View.Nodes[3].Id);
        await D.Look("tab3");
        int pressed = 0;
        C.Many = new() { Text = Ms2.Ui.Extended.ClaimAllTrophies.Text, Ready = () => true, Press = () => pressed++ };
        await D.Frames(3);
        await D.Look("many");
        await D.Tap(w.List, "many");
        D.Check(pressed == 1, "the lit button's tap goes on");
        C.Many = new() { Text = Ms2.Ui.Extended.ClaimAllTrophies.Text, Ready = () => false, Press = () => pressed++ };
        await D.Frames(3);
        await D.Look("many-off");
        await D.Tap(w.List, "many");
        D.Check(pressed == 1, "the unlit button asks for nothing");
        C.Many = null;
        await D.Frames(3);
        D.Sent.Clear();
        int row = Enumerable.Range(0, w.View.Count).First(w.View.CanClaim), id = w.View.IdOf(row);
        await D.Tap(w.List, $"claim {id}", 2);
        D.Once<object>("two taps on a reward ask once");
        await D.Tap(w.List, $"mark {id}");
        D.Once<object>("a mark is sent");
        await D.Tap(w.List, $"trophy {id}");
        D.Check(w.View.IsOpen(row), "a row opens");
        await D.Look("open");
        await D.Tap(w.List, $"grade {id} {w.View.RowOf(row).Grades[0].Grade}");
        await D.Look("grade");
        await D.Press(Key.Escape);
        D.Check(w.PopupName == null && D.IsOpen, "Back shuts the panel alone");
        await D.Tap(w.List, "kinds");
        await D.Look("kinds");
        await D.Tap(w.Popup, "kind all");
        await D.Tap(w.Popup, "kinds ok");
        D.Check(w.View.KindsOpen, "without a kind there is no way on");
        await D.Tap(w.Popup, "kinds cancel");
        D.Check(!w.View.KindsOpen && w.PopupName == null, "cancel shuts the box");
        await D.Tap(w.Tree, "category " + w.View.Nodes[1].Id);
        await D.Swipe(w.List, 2500);
        await D.Swipe(w.List, 2500);
        D.Check(w.List.List.Scroll.Offset > 0, "a finger moves the list");
        await D.Look("swiped");
        await D.Tap(w.List, "filter 2");
        await D.Look("completed");
        await D.Tap(w.List, "filter 0");
        int all = w.View.Count;
        await D.Tap(w.Bar, "search");
        await D.Type(Word(w.View));
        await D.Look("typing");
        await D.Press(Key.Enter);
        await D.Seconds(0.3);
        D.Check(w.View.Count > 0 && w.View.Count < all, $"the search finds some: {w.View.Count} of {all}");
        await D.Look("found");
        await D.Tap(w.Bar, "clear search");
        D.Check(w.View.Count == all, "the cross brings all of them back");
        D.Sent.Clear();
    }
}
