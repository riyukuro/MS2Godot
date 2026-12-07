using System;
using System.Collections.Generic;
using System.Reflection;
using Godot;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2Godot.Net;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/ox_quiz_entry.tscn): the UGC OX quiz buttons in the live HUD.
/// 1. The game scene's open list (uiservice.cpp:758-759) opens the quiz buttons 0x4f7d in the own house only while the event is
///    enabled (UIOxQuizDialog::vfunc_65, uioxquizdialog.cpp:51): not while disabled, not in another account's house.
/// 2. The buttons' cool time check is the own house on a field of map type 3 (FUN_1418fd280, FUN_1418fd2f0, uicommon.cpp:353, :373),
///    and the promote's shutdown check is the content shutdown 0x3d (unit_140dfef30_ugcoxevent.cpp:198).
/// 3. The system menu reads the HUD's host flag for the event field's leave warning (unit_140dfef30_ugcoxevent.cpp:341).
/// Quits with 0 when all checks pass, else 1.
/// </summary>
public partial class OxQuizEntryCheck : Node
{
    public override void _Ready()
    {
        GetTree().Root.Size = new Vector2I(1280, 720);
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new OxQuizEntryDriver());
    }
}

/// <summary>Driver at tree root so it outlives the ChangeSceneToFile into res://ui/hud.tscn.</summary>
public partial class OxQuizEntryDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    const long Own = 7001, Other = 7002;
    const int HomeField = 62000000;
    LiveSession session;
    HudScene hud;
    int stage, wait;
    readonly List<string> fails = new();
    readonly ulong startMs = Time.GetTicksMsec();

    void Check(bool ok, string what) { if (!ok) fails.Add(what); }

    void Finish()
    {
        if (LiveSession.Instance == session && session != null && !session.IsInsideTree())
        {
            typeof(LiveSession).GetProperty("Instance")!.SetValue(null, null);
            session.Free();
            session = null;
        }
        foreach (var f in fails) GD.Print("ox_quiz_entry FAIL: " + f);
        GD.Print(fails.Count == 0 ? "ox_quiz_entry OK" : $"ox_quiz_entry {fails.Count} failures");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
        SetProcess(false);
    }

    public override void _Ready()
    {
        session = new LiveSession();
        typeof(LiveSession).GetField("selfObject", Private)!.SetValue(session, 1);
        typeof(LiveSession).GetProperty("Instance")!.SetValue(null, session);
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }

    void SetOwner(long owner) => typeof(CubeMapInfo).GetProperty("Owner")!.SetValue(session.CubeMap, owner);

    void OpenOnEntry() => typeof(HudScene).GetMethod("OpenHomeResizeOnEntry", Private)!.Invoke(hud, null);

    void SetHud(string field, object value) => typeof(HudScene).GetField(field, Private)!.SetValue(hud, value);

    OxQuizDialogController OxController => (OxQuizDialogController)typeof(HudScene).GetField("oxQuiz", Private)!.GetValue(hud);

    public override void _Process(double delta)
    {
        if (Time.GetTicksMsec() - startMs > 240_000) { fails.Add($"timed out at stage {stage}"); Finish(); return; }
        try
        {
            if (stage == 0)
            {
                if (GetTree().CurrentScene is not HudScene h || !Field.LoadComplete) return;
                if (++wait < 30) return;
                hud = h;
                var packs = Ms2.Formats.Pack.PackSet.Shared(Settings.DataDir);
                Check(HomeOptionHost.FieldIsHome(packs, HomeField), $"precondition: field {HomeField} has map type 3 in this data set");
                var hudModel = (Ms2.Ui.UiModel)typeof(HudScene).GetField("hudModel", Private)!.GetValue(hud)!;
                Check(hudModel.HasLocalPlayer, "precondition: the HUD has the local player");
                typeof(LiveSession).GetField("accountId", Private)!.SetValue(session, Own);
                var enter = new ServerEnter { ObjectId = 1, CharacterId = 1, Channel = 1, Wallet = new long[14], UnlockedMaps = Array.Empty<int>(), UnlockedTaxis = Array.Empty<int>() };
                typeof(LiveSession).GetField("entry", Private)!.SetValue(session,
                    new GameEntry(enter, null, new RequestFieldEnter(0, HomeField, 0, 0, 0, 0, default, default, 0)));
                Check(session.FieldId == HomeField, "precondition: the session's field is the home field");

                // 1. the entry open
                SetOwner(Own);
                SetHud("oxQuizEnable", false);
                OpenOnEntry();
                Check(hud.OxQuiz == null, "the quiz buttons opened in the own house while the event is not enabled");
                SetOwner(Other);
                SetHud("oxQuizEnable", true);
                OpenOnEntry();
                Check(hud.OxQuiz == null, "the quiz buttons opened in another account's house");
                SetOwner(Own);
                OpenOnEntry();
                Check(hud.OxQuiz != null, "the quiz buttons did not open on entering the own house with the event enabled");

                // 2. the cool time and shutdown checks
                var ox = OxController;
                Check(ox != null, "no quiz buttons controller");
                if (ox != null)
                {
                    Check(ox.CoolTimeActive(), "the cool time check is off in the own house on a map type 3 field");
                    SetOwner(Other);
                    Check(!ox.CoolTimeActive(), "the cool time check is on in another account's house");
                    SetOwner(Own);
                    Check(!ox.CreateShutdown(), "the promote is shut down without the content shutdown");
                    session.ContentShutdown.Apply(new ushort[] { 0x3d });
                    Check(ox.CreateShutdown(), "the content shutdown 0x3d does not shut the promote down");
                    session.ContentShutdown.Clear();
                }

                // 3. the system menu's host flag
                SetHud("ugcOxHost", true);
                typeof(HudScene).GetMethod("OpenSystemMenu", Private)!.Invoke(hud, null);
                var menu = (SystemMenuController)typeof(HudScene).GetField("systemMenu", Private)!.GetValue(hud);
                var hostHook = typeof(SystemMenuController).GetField("UgcOxHost")?.GetValue(menu) as Func<bool>;
                Check(hostHook != null, "the system menu has no UGC OX host hook");
                if (hostHook != null)
                {
                    Check(hostHook(), "the system menu does not see the HUD's host flag");
                    SetHud("ugcOxHost", false);
                    Check(!hostHook(), "the system menu keeps the host flag after it was cleared");
                }
                menu?.Close();
                Finish();
            }
        }
        catch (Exception e)
        {
            fails.Add($"stage {stage} threw {e}");
            Finish();
        }
    }
}
