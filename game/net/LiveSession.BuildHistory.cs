using System;
using Godot;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Ui;

namespace Ms2Godot.Net;

/// <summary>Own addition: undo and redo of the player's own building (<see cref="Ms2.Ui.BuildHistory"/>) in the session. The
/// requests sent by hand and the server's answers come in here; keys and buttons call <see cref="BuildUndo"/> and
/// <see cref="BuildRedo"/>.</summary>
public partial class LiveSession
{
    BuildHistory buildHistory;

    /// <summary>The own changes of this building session.</summary>
    public BuildHistory BuildSteps => buildHistory ??= new BuildHistory(CubeCraft, Furnishing, p => { LogBuildStep(p); Send(p); })
    {
        Dead = () => Me.Dead,
        FreeRoom = () => CurrentEntry is { } at && DesignLabField.IsDesignLab(at.MapId, at.InstanceType),
        Say = SayBuildStep,
        Changed = () => BuildStepsChanged?.Invoke(),
    };

    /// <summary>The character or the session ends: the list goes, with a request still on its way and the piece it held.</summary>
    void DropBuildSteps()
    {
        var old = buildHistory;
        buildHistory = null;
        old?.Reset();
    }

    /// <summary>Raised when the undo or redo button would change.</summary>
    public event Action BuildStepsChanged;

    /// <summary>Building by keys and buttons needs the open furnishing window, as the client's own edit keys do.</summary>
    bool MayStepBuild => CubeCraft.InCubeMode && PaletteHotKey != null && World.NpcTalk.Current?.Open != true;

    public bool BuildUndo() => MayStepBuild && BuildSteps.Undo();

    public bool BuildRedo() => MayStepBuild && BuildSteps.Redo();

    /// <summary>Whether an edit by hand has to wait for an undo or redo on its way; it then drops the presses still to do.</summary>
    public bool BuildStepsHold()
    {
        if (buildHistory is not { Busy: true } h) return false;
        h.StopAfterThis();
        return true;
    }

    /// <summary>The key press is the undo (1) or the redo (-1) of the build mode, else 0.</summary>
    public int BuildStepKey(InputEventKey k)
    {
        if (!CubeCraft.InCubeMode || PaletteHotKey == null) return 0;
        return BuildStepOf?.Invoke(k) ?? 0;
    }

    /// <summary>The key table's answer for a key event: undo (1), redo (-1) or neither (0). The furnishing window's host sets it.</summary>
    public Func<InputEventKey, int> BuildStepOf;

    static string BuildStepText(BuildHistoryNote note) => note switch
    {
        BuildHistoryNote.KeepsState => OwnWords.Of("This change is final: the furnishing keeps contents or settings that would be lost."),
        BuildHistoryNote.ChangedSince => OwnWords.Of("Skipped: this spot looks different by now."),
        BuildHistoryNote.NotStored => OwnWords.Of("Skipped: the piece is no longer in your furnishing storage, and undo and redo never buy one."),
        BuildHistoryNote.OwnerOnly => OwnWords.Of("Skipped: doing this again would be paid from the home's budget."),
        BuildHistoryNote.BoughtStays => OwnWords.Of("The bought piece is now in your furnishing storage. The money does not come back."),
        _ => OwnWords.Of("The server did not answer. The list of building steps starts over."),
    };

    void SayBuildStep(BuildHistoryNote note)
    {
        GD.Print($"live: build step: {note}");
        SystemNoticeSink?.Invoke(BuildStepText(note));
    }

    static void LogBuildStep(Ms2.Net.Wire.IOutPacket p) => GD.Print(p switch
    {
        CubePlaceRequest q => $"live: build step: RequestCube mode {q.Mode} cell 0x{q.CellKey:x} item {q.Item?.ItemId ?? 0} yaw {q.Yaw}",
        CubeRemoveRequest q => $"live: build step: RequestCube remove cell 0x{q.CellKey:x}",
        CubeRotateRequest q => $"live: build step: RequestCube rotate cell 0x{q.CellKey:x}",
        CubeCraftItemRequest q => $"live: build step: hold item {q.Item?.ItemId ?? 0}",
        _ => $"live: build step: {p.GetType().Name}",
    });

    /// <summary>A place, remove or turn request by hand goes out.</summary>
    void SendBuild(Ms2.Net.Wire.IOutPacket request)
    {
        BuildSteps.Sent(request);
        Send(request);
    }

    void TickBuildSteps() => buildHistory?.Tick(System.Environment.TickCount64);

    /// <summary>The server's answer that places, removes or turns a cube goes to the map through this, so that the history sees the cell
    /// before and after. An error names no cell and stops a run.</summary>
    bool ApplyBuildAnswer(byte mode, int error, int characterId, int cell, Func<bool> apply)
    {
        bool own = selfObject != -1 && characterId == selfObject;
        if (buildHistory is not { } h) return apply();
        if (error != 0)
        {
            if (own) h.Refused(mode, error);
            return apply();
        }
        var before = h.Before(cell);
        bool done = apply();
        if (done) h.After(before, mode, own);
        return done;
    }

    /// <summary>A run's answer for another cell than the build tool's leaves the guide as it is: the client hides it over the piece just
    /// placed and shows it again where one was removed, which always is the tool's own cell there.</summary>
    CubeCraftState.PlaceAnswer KeepGuide(int cell, Func<CubeCraftState.PlaceAnswer> answer)
    {
        if (buildHistory is not { Busy: true } || CubeCraft.Current is not { } craft) return answer();
        var (x, y, z) = CubeCell.Unpack(cell);
        bool elsewhere = CubeCell.Key(x, y, z) != CubeCell.Key(craft.Cell), seen = craft.GuideVisible;
        var said = answer();
        if (elsewhere) craft.SetGuideVisible(seen);
        return said;
    }
}
