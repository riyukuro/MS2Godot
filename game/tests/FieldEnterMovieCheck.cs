using Godot;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/field_enter_movie.tscn, with game data): the field enter's transition movie (CUIService::PlayCurrentCutScene
/// at the end of a field's load, UICutSceneMovie::PlayDefaultScene, table/loadingimage.xml by the field entered and the map left). It
/// opens the HUD offline and moves through FieldContents.ServerMove: to 3000014, then to 2000146 (Common/shadow_to_normal.usm plays in
/// the usm layer with no cut scene id; its skip stops it at once and sends nothing), back to 3000014 (Common/normal_to_shadow.usm, left
/// to play into the next move), to 2000062 (no row for it from 3000014: nothing), then 2000189 and 2000158 (Common/GoldusElevatorUP.usm).
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class FieldEnterMovieCheck : Node
{
    public override void _Ready()
    {
        GetTree().Root.Size = new Vector2I(1280, 720);
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new FieldEnterMovieDriver());
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

/// <summary>The check's driver, at the tree root so it outlives the scene change to the HUD.</summary>
public partial class FieldEnterMovieDriver : Node
{
    static readonly (int Map, string Movie)[] Route =
    {
        (3000014, null), (2000146, "Common/shadow_to_normal.usm"), (3000014, "Common/normal_to_shadow.usm"), (2000062, null),
        (2000189, null), (2000158, "Common/GoldusElevatorUP.usm"),
    };
    HudScene hud;
    CutSceneMovie movie;
    int stage = -1, wait, sends, failures, moves;
    readonly ulong startMs = Time.GetTicksMsec();

    void Fail(string what) { failures++; GD.Print("field enter movie: FAIL " + what); }

    bool Settled() => Field.LoadComplete && GetTree().GetFirstNodeInGroup(FieldContents.Group) is FieldContents { Portals: not null };

    public override void _Process(double delta)
    {
        if (Time.GetTicksMsec() - startMs > 480_000) { Fail($"timed out at stage {stage}"); Finish(); return; }
        if (stage == -1)
        {
            if (GetTree().CurrentScene is not HudScene h || !Settled()) return;
            if (++wait < 30) return;
            hud = h; wait = 0;
            hud.OfflineCutSceneMovie = movie = new CutSceneMovie(_ => sends++) { Layers = MovieLayerHost.Layers };
            Move();
            return;
        }
        if (!Settled() || hud.FieldMoves != moves) { wait = 0; return; }
        if (++wait < 20) return;
        wait = 0;
        var (map, expected) = Route[stage];
        string seen = hud.LastFieldEnterMovie;
        GD.Print($"field enter movie: move {stage + 1} to {map}: {seen}; playing {movie.IsPlaying} path {movie.Path} id {movie.CutSceneId} usm layer {hud.CutSceneVideoShown}");
        if (!seen.StartsWith($"field {map} ")) Fail($"move {stage + 1}: the check ran for another field: {seen}");
        if (expected == null)
        {
            if (!seen.EndsWith(": none")) Fail($"move {stage + 1} to {map}: a movie played: {seen}");
        }
        else
        {
            if (!seen.EndsWith(": " + expected)) Fail($"move {stage + 1} to {map}: expected {expected}, got {seen}");
            if (!movie.IsPlaying || movie.Path != expected) Fail($"move {stage + 1}: the movie does not play ({movie.Path})");
            if (movie.CutSceneId != 0) Fail($"move {stage + 1}: the movie has the cut scene id {movie.CutSceneId}");
            if (!hud.CutSceneVideoShown) Fail($"move {stage + 1}: the usm layer is not shown");
            if (stage == 1)
            {
                movie.Exit();      // the skip: no cut scene id, so it stops at once and sends nothing
                if (movie.IsPlaying || sends != 0) Fail($"the skip left the movie playing ({movie.IsPlaying}) or sent ({sends})");
            }
        }
        if (stage == Route.Length - 1) { movie.Stop(); Finish(); return; }
        Move();
    }

    void Move()
    {
        stage++;
        moves = hud.FieldMoves + 1;
        FieldContents.ServerMove(GetTree(), Route[stage].Map);
    }

    void Finish()
    {
        GD.Print("field enter movie: " + (failures == 0 ? "OK" : $"FAIL {failures}") + $", {stage + 1} moves, sends {sends}");
        GetTree().Quit(failures == 0 ? 0 : 1);
        SetProcess(false);
    }
}
