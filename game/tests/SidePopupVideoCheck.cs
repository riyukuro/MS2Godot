using System;
using System.Linq;
using System.Reflection;
using Godot;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/side_popup_video.tscn): the side popup's movie plays its video. The dungeon of the Crimson Balrog
/// sends a Trigger 0x13 popup of kind 1 whose name is the video ("Common/WorldInvasionScene1.usm"): SidePopupMovie.popupTalk
/// (uisidepopuptalk) plays it in m_contents.m_videoPlayer, over the popup's frame, and the stream's NetStream.Play.Stop hides
/// the popup again (onMovieStatus -> onTimeout) so the minimap and the quest guide, hidden for the popup of kind 1
/// (uisidepopuptalk_1.cpp, SetMinimapAndQuestGuideVisible @0x140e886f0), come back. On the offline HUD it shows that popup and
/// checks that the video is read and playing at the movie's volume, that it is placed over the frame, that the minimap is hidden
/// meanwhile, and that the stop of the stream ends the video, hides the popup and shows the minimap again. Needs MS2_DATA
/// (or local.cfg). Quits with 0 when all hold, else 1.
/// </summary>
public partial class SidePopupVideoCheck : Node
{
    public override void _Ready()
    {
        FieldContents.ShowInputGuide = false;
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new SidePopupVideoDriver());
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

/// <summary>The check's driver, at the tree root so it outlives the scene change to the HUD.</summary>
public partial class SidePopupVideoDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    const string Movie = "Common/WorldInvasionScene1.usm";
    HudScene hud;
    MovieVideo video;
    int wait, failures;
    readonly ulong startMs = Time.GetTicksMsec();
    enum Phase { Hud, Loading, Playing, Stopped }
    Phase phase;

    static object Get(object o, string name) => o?.GetType().GetField(name, Private)?.GetValue(o);
    void Fail(string what) { failures++; GD.Print("side popup video: FAIL " + what); }
    bool MinimapShown() => Get(hud, "minimap") is MovieDialog { Host.Entity: { } e } m && Ms2.Avm2.Rt.ToBoolean(m.Host.Get(e, "visible"));

    bool Settled() => Field.LoadComplete && GetTree().GetFirstNodeInGroup(FieldContents.Group) is FieldContents { Portals: not null };

    public override void _Process(double delta)
    {
        if (Time.GetTicksMsec() - startMs > 240_000) { Fail($"timed out in {phase}"); Finish(); return; }
        if (phase == Phase.Hud)
        {
            if (GetTree().CurrentScene is not HudScene h || !Settled()) return;
            if (++wait < 30) return;
            hud = h; wait = 0;
            if (Get(hud, "sidePopup") is not SidePopupTalkController popup) { Fail("the HUD has no side popup"); Finish(); return; }
            if (!MinimapShown()) Fail("the minimap is not shown before the popup");
            // the Trigger 0x13 popup of kind 1 the dungeon sends: no duration, the video's name
            popup.ShowPopup(new SidePopupTalkParam(1, Movie, "", 0, "", "", ""));
            phase = Phase.Loading;
            return;
        }
        if (hud == null || !IsInstanceValid(hud)) { Fail("the HUD was freed"); Finish(); return; }
        if (phase == Phase.Loading)
        {
            video = (Get(hud, "sidePopupMovie") as MovieDialog)?.GetChildren().OfType<MovieVideo>().FirstOrDefault();
            if (video == null) { if (++wait > 600) { Fail("the side popup's movie has no video player"); Finish(); } return; }
            if (video.Player.MovieName != Movie || video.Player.Video == null) { if (++wait > 1200) { Fail($"the video is not read (playing '{video.Player.MovieName}')"); Finish(); } return; }
            wait = 0;
            if (!video.Visible) Fail("the video is not drawn over the popup's frame");
            // the movie sets the video to its 570x354 frame; the drawn size is the video's bounds under the dialog's matrix
            float ui = UiScale.For(GetViewport().GetVisibleRect().Size);
            var drawn = new Vector2(video.Player.Size.X * video.Transform.X.Length(), video.Player.Size.Y * video.Transform.Y.Length()) / ui;
            if (Mathf.Abs(drawn.X - 570f) > 2f || Mathf.Abs(drawn.Y - 354f) > 2f) Fail($"the video is drawn {drawn} stage units, not the popup frame's 570x354");
            if (video.Player.SoundVolume <= 0f) Fail("the video's volume is 0 (the movie volume was not followed)");
            if (MinimapShown()) Fail("the minimap is shown while the video popup is");
            GD.Print($"side popup video: playing {video.Player.MovieName} size {video.Player.Size} volume {video.Player.SoundVolume}");
            // the end of the video: the client's stream raises NetStream.Play.Stop
            video.RaiseStop();
            phase = Phase.Playing;
            return;
        }
        if (phase == Phase.Playing)
        {
            // the popup hides over a few frames (onHide, onHideComplete): the video stops and the minimap is back
            if (MinimapShown() && !video.Player.Playing)
            {
                // the popup's movie stays loaded until the field is left: with nothing playing the host's per-frame follow
                // allocates nothing
                video.Sync();
                long before = GC.GetAllocatedBytesForCurrentThread();
                var clock = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < 600; i++) video.Sync();
                clock.Stop();
                long perCall = (GC.GetAllocatedBytesForCurrentThread() - before) / 600;
                GD.Print($"side popup video: idle follow allocates {perCall} B and takes {clock.Elapsed.TotalMilliseconds * 1000 / 600:F1} us per frame");
                if (perCall > 0) Fail($"the idle video host allocates {perCall} B per frame");
                phase = Phase.Stopped;
                return;
            }
            if (++wait > 600)
            {
                Fail($"after the stop: video playing {video.Player.Playing}, minimap shown {MinimapShown()}");
                Finish();
            }
            return;
        }
        Finish();
    }

    void Finish()
    {
        SetProcess(false);
        GD.Print($"side popup video: {(failures == 0 ? "ok" : "FAIL")}, {failures} failures");
        GetTree().Quit(failures == 0 ? 0 : 1);
    }
}
