using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>
/// The open state of the trigger editor (UITriggerEditorDialog, UI 0x4e6b) and the cube it edits, the part of the dialog the
/// cube labels (UICubeUGCHead::CanShowLabel, uicubeugchead.cpp:83) and the cube table read:
/// <list type="bullet">
/// <item>FunctionCube mode 6 with the flag set, from the own pc, on a kind 3 cube of sub-kind 1 (FUN_14122f270,
/// functioncubeobject.cpp:2430-2450) runs CFunctionCubeObject::OpenTriggerEditor (@0x141228060, :1029-1040): an open
/// editor is closed first (CUIService::CloseDialog, uiservice.cpp:1604-1612, runs the dialog's close), then the dialog opens on
/// the cube (SetCube). The flag clear is not read (:2430-2450).</item>
/// <item>The dialog's close (UITriggerEditorDialog::vfunc_67 @0x141b2a0f0, uitriggereditordialog.cpp:191-199) sends
/// FunctionCube u8 7 and the cube id, which the server reads as the cube's release.</item>
/// <item>The edited cube's removal (FUN_141230df0, functioncubeobject.cpp:2682-2689) closes the dialog; any other cube's
/// refreshes its install list.</item>
/// </list>
/// <para>The dialog itself is not ported, so nothing closes it from the screen. Stand-in: the flag clear of the edited
/// cube's own use (the server's 2 to 1 toggle, the second action key press) closes it here, without the close packet (the
/// server released the cube already). The field leave and the character leave drop it without a packet: the UI goes with the
/// field, and the server's field leave releases the cube.</para>
/// </summary>
public sealed class TriggerEditor
{
    /// <summary>The trigger editor's dialog sub-kind (the cube's sub-kind 1, FUN_14122f270 :2440-2443).</summary>
    public const int DialogSubKind = 1;

    /// <summary>The cube the open editor edits (UITriggerEditorDialog::m_strCube); null while closed.</summary>
    public string CubeId { get; private set; }

    /// <summary>CUIService::IsDialogOpen(0x4e6b).</summary>
    public bool IsOpen => CubeId != null;

    FunctionCubes watched;

    /// <summary>The close's FunctionCube mode 7 with the cube id (uitriggereditordialog.cpp:191-199).</summary>
    public Action<string> SendClose;

    /// <summary>The open state changed (the labels follow it).</summary>
    public event Action Changed;

    /// <summary>The use reply (FunctionCube mode 6) as the cube table applied it: the own use that asks for the editor opens
    /// it; the stand-in closes it on the edited cube's own flag clear.</summary>
    public void OnUse(FunctionCubeReply m, FunctionCubes.UseResult r, long ownCharacterId, FunctionCubes table)
    {
        if (m == null || m.Kind != FunctionCubeKind.Use) return;
        if (r.Action == FunctionCubes.UseAction.OpenDialog && r.Dialog == DialogSubKind && r.Cube != null)
        {
            Open(r.Cube.Id, table);
            return;
        }
        if (!m.Flag && m.Owner == ownCharacterId && IsOpen && string.Equals(m.CubeId, CubeId, StringComparison.Ordinal))
            Reset();
    }

    /// <summary>CFunctionCubeObject::OpenTriggerEditor (@0x141228060): an open editor closes (its close packet), then the
    /// editor opens on <paramref name="cubeId"/>.</summary>
    /// <param name="table">The cube table of the field, watched for the cube's removal while open.</param>
    public void Open(string cubeId, FunctionCubes table = null)
    {
        if (string.IsNullOrEmpty(cubeId)) return;
        if (IsOpen) Close();
        Watch(table);
        Set(cubeId);
    }

    /// <summary>The dialog's close (vfunc_67): the FunctionCube mode 7 of the edited cube.</summary>
    public void Close()
    {
        if (!IsOpen) return;
        string id = CubeId;
        Watch(null);
        Set(null);
        SendClose?.Invoke(id);
    }

    /// <summary>The cube table removed <paramref name="cubeId"/> (functioncubeobject.cpp:2682-2689): the edited cube's
    /// removal closes the editor.</summary>
    public void OnCubeRemoved(string cubeId)
    {
        if (IsOpen && string.Equals(cubeId, CubeId, StringComparison.Ordinal)) Close();
    }

    /// <summary>The field or the character leaves: the editor goes with the UI, no packet.</summary>
    public void Reset()
    {
        Watch(null);
        Set(null);
    }

    void Watch(FunctionCubes table)
    {
        if (ReferenceEquals(table, watched)) return;
        if (watched != null) watched.Removed -= OnRemoved;
        watched = table;
        if (watched != null) watched.Removed += OnRemoved;
    }

    void OnRemoved(FunctionCubes.Cube c) => OnCubeRemoved(c?.Id);

    void Set(string id)
    {
        if (string.Equals(id, CubeId, StringComparison.Ordinal)) return;
        CubeId = id;
        Changed?.Invoke();
    }
}
