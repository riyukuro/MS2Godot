using System.Collections.Generic;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Net;

// The tree watering event: CGameRule's TreeWateringContext, TreeWateringAction (action key 0x1c), StateTreeWatering (0x3e) of the
// own pc and the TreeWatering answer.
public partial class LiveSession
{
    /// <summary>CGameRule::GetTreeWatering, kept from the GameEvent messages.</summary>
    public readonly TreeWateringRule TreeWaterings = new();

    TreeWateringState treeWatering;
    int treeWateringStateAtBegin;
    /// <summary>The loaded field's entities, for FindEntityByName(the context's tree name).</summary>
    IReadOnlyList<FieldEntity> treeFieldEntities;
    /// <summary>The facts TreeWateringAction::vfunc_1 read last (its m_n18 / m_n1c), which vfunc_2 and vfunc_6 use.</summary>
    TreeWateringFacts treeFacts;

    /// <summary>GetCurStateId() is 0x3e.</summary>
    public bool TreeWateringRuns => treeWatering is { Running: true };

    void AttachTreeWateringField(IReadOnlyList<FieldEntity> entities) => treeFieldEntities = entities;

    /// <summary>FindEntityByName: the first field entity of that name and its Position.</summary>
    bool FindTree(string name, out Vec3 at)
    {
        at = default;
        if (string.IsNullOrEmpty(name) || treeFieldEntities == null) return false;
        foreach (var e in treeFieldEntities)
        {
            if (!string.Equals(e.Name, name, System.StringComparison.Ordinal)) continue;
            at = e.Position;
            return true;
        }
        return false;
    }

    /// <summary>TreeWateringAction::vfunc_1 (@0x1409602c0) from the player's point <paramref name="at"/>.</summary>
    public bool PollTreeWatering(Vec3 at)
    {
        var ctx = TreeWaterings.Current;
        if (ctx == null) return false;
        var f = new TreeWateringFacts
        {
            Usable = selfObject >= 0 && MoveGatePasses() && !Me.Dead,
            State = OwnCurStateIdNow,
            Now = ServerTime,
            Watered = treeFacts.Watered,        // m_n18 / m_n1c stay as read last until the next read in range
            Bonused = treeFacts.Bonused,
        };
        bool stateOk = f.State != TreeWateringAction.StateId && f.State != 0x1e;
        if (f.Usable && stateOk && FindTree(ctx.TreeName, out var tree))
        {
            f.TreeFound = true;
            double dx = at.X - tree.X, dy = at.Y - tree.Y;
            f.PlanarDistance = (float)System.Math.Sqrt(dx * dx + dy * dy);
            if (f.PlanarDistance < TreeWateringAction.Range)
            {
                f.Watered = UserValues.GetInt(0, TreeWateringAction.WateredValue, ctx.EventId, 0);
                f.Bonused = UserValues.GetInt(0, TreeWateringAction.BonusedValue, ctx.EventId, 0);
                f.HasWaterItem = f.Watered < ctx.DailyLimit && FirstItemUid(ctx.WaterItemId) != 0;
            }
        }
        treeFacts = f;
        return TreeWateringAction.Applies(ctx, f);
    }

    /// <summary>TreeWateringAction::vfunc_2 (@0x1409606a0): vfunc_59(0x3e, StateTreeWateringData(animation), kind).</summary>
    public void UseTreeWatering()
    {
        if (selfObject < 0 || player == null || !IsInstanceValid(player)) return;
        var ctx = TreeWaterings.Current;
        if (ctx == null) return;
        treeFacts.HasWaterItem = FirstItemUid(ctx.WaterItemId) != 0;
        treeFacts.Now = ServerTime;
        int kind = TreeWateringAction.Activate(ctx, treeFacts, out string anim);
        if (LiveCheck) GD.Print($"live: tree watering use: kind {kind:x} anim '{anim}' watered {treeFacts.Watered}/{ctx.DailyLimit} bonus {treeFacts.Bonused}/{ctx.BonusLimit}");
        if (kind == 0) return;
        var k = Constants();
        int ms = TreeWateringState.Duration(kind, (key, def) => k?.Int(key, def) ?? def);
        treeWatering = new TreeWateringState(new TreeWateringHost(this));
        treeWateringStateAtBegin = Me.State;
        treeWatering.Begin(kind, ms, anim);
    }

    /// <summary>TreeWateringAction::vfunc_6 (@0x140960a10): the tooltip caption.</summary>
    string TreeWateringCaption()
    {
        int id = TreeWateringAction.CaptionId(TreeWaterings.Current, treeFacts);
        return id == 0 ? "" : MessageBoxData.Common(id) ?? "";
    }

    /// <summary>CSceneStateGame::OnTreeWatering (scenestategame.cpp:6773-6803): ShowSystemNotice(text, 1, 1).</summary>
    void OnTreeWatering(TreeWateringMessage m)
    {
        int id = m.NoticeId(out bool formatted);
        if (LiveCheck) GD.Print($"live: TreeWatering mode {m.Mode} result {m.Result} ({m.A}, {m.B}) notice {id:x}");
        if (id == 0) return;
        string text = MessageBoxData.Common(id) ?? "";
        SystemNoticeSink?.Invoke(formatted ? Ms2.Quest.ClientFormat.Format(text, m.A, m.B) : text);
    }

    /// <summary>The state is no longer the own state, as <see cref="HomeCallStateLeft"/> decides it.</summary>
    bool TreeWateringStateLeft() =>
        selfObject < 0 || player == null || !IsInstanceValid(player) || Me.Dead || Me.State != treeWateringStateAtBegin
        || player.Mount != null || player.DeathHoldsMove || player.SkillSequence != null;

    /// <summary>StateTreeWatering::vfunc_8 each frame with the move input. True: the move input is held.</summary>
    bool TreeWateringHoldsMove(bool moveInput)
    {
        if (treeWatering == null) return false;
        if (TreeWateringStateLeft()) { treeWatering.LeaveState(); treeWatering = null; return false; }
        bool held = treeWatering.Update(moveInput);
        if (LiveCheck && treeWatering.Finished) GD.Print($"live: tree watering ended: {(treeWatering.Sent ? $"sent TreeWatering kind {treeWatering.Kind:x}" : "left, nothing sent")}");
        if (treeWatering.Finished) treeWatering = null;
        return held;
    }

    /// <summary>A hit that changes the state (vfunc_5) or keeps it (vfunc_6, the idle): either way the state ends.</summary>
    void HitTreeWatering()
    {
        if (treeWatering == null) return;
        treeWatering.Hit();
        treeWatering = null;
    }

    /// <summary>The own pc goes (a field move): the state goes with it and nothing is sent.</summary>
    void DropTreeWatering()
    {
        treeWatering = null;
        treeFacts = default;
    }

    sealed class TreeWateringHost : ITreeWateringHost
    {
        readonly LiveSession s;
        public TreeWateringHost(LiveSession s) { this.s = s; }

        bool Own => s.player != null && IsInstanceValid(s.player);
        public void Send(IOutPacket packet) => s.Send(packet);
        public string Common(int id) => MessageBoxData.Common(id);
        public void ReleaseHeldItem() => s.HeldItem.EnterState(HeldItemState.TreeWatering, s.Send);

        public void StartCasting(ICastingEventListener listener, string text, int durationMs) =>
            s.CastingBar?.StartCastingText(listener, text ?? "", durationMs, showTime: false, activeBar: true, endText: "");

        public void CancelCasting() => s.CastingBar?.Cancel();

        public void PlayAnimation(string name)
        {
            if (Own && !string.IsNullOrEmpty(name)) s.player.StartInteractAnim(name, true);
        }

        public void PlayIdle()
        {
            if (Own) s.player.StopInteractAnim();
        }
    }
}
