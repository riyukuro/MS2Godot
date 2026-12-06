using Ms2.Net.Packets;
using Ms2.Net.Wire;

namespace Ms2.Ui.Hud;

/// <summary>
/// UIUGCCubeNoticeDialog (uiugccubenoticedialog.cpp, UI 0x4f51, movie uiugccubenoticedialog): the notice cube's edit box,
/// opened by OnHomeAction kind 12 sub 1 (FUN_140faf900: the cube key, the message and the distance). OnLoadComplete binds
/// m_dragBar and the close button m_btnClose, then setData(message, distance). The movie's one callback (vfunc_28) is OnApply.
/// </summary>
public sealed class UgcCubeNoticeDialogController : UiController
{
    public const int UiId = 0x4f51;

    public override string Movie => "uiugccubenoticedialog";
    protected override string EntityMethod => "setData";
    public override string TypeName => "UGCCubeNoticeDialog";

    public int CubeKey { get; private set; }
    public string Message { get; private set; } = "";
    public byte Distance { get; private set; }

    public Func<IOutPacket, bool> Send = _ => false;
    public Action OpenRequested = () => { };
    /// <summary>ShowSystemNotice(text, 1, 1).</summary>
    public Action<string> Notice = _ => { };
    /// <summary>FUN_1402266e0: the ban word check; false with the notice text when a word is refused.</summary>
    public Func<string, (bool Ok, string Message)> Check = _ => (true, "");

    /// <summary>FUN_140faf900: keeps the cube, message and distance, then opens.</summary>
    public void Open(HomeActionPacket.CubeNoticeEdit m)
    {
        CubeKey = m.CubeKey;
        Message = m.Text ?? "";
        Distance = m.Distance;
        OpenRequested();
    }

    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        if (Host.Child("m_dragBar") is { } bar) Host.Invoke(Host.Entity, "setDragBar", bar);
        if (Host.Child("m_btnClose") is { } x)
        {
            Func<object[], object> f = _ => { Close(); return null; };
            Host.Invoke(x, "addEventListener", "buttonClick", f, false, 0, false);   // BindCloseButton
        }
        if (Host?.Entity != null) Host.Invoke(Host.Entity, "setData", Message, (int)Distance);
    }

    public override bool OnCallback(string name, object[] args)
    {
        if (!string.Equals(name, "OnApply", StringComparison.OrdinalIgnoreCase)) return false;
        string text = Host?.Child("m_textMessage") is { } t ? Ms2.Avm2.Rt.ToString(Host.Get(t, "text")) : Message;   // OnApply keeps m_strMessage without the child
        int distance = Host?.Child("m_sliderDistance") is { } s ? (int)Ms2.Avm2.Rt.ToNumber(Host.Get(s, "value")) : Distance;
        Apply(text, distance);
        return true;
    }

    /// <summary>
    /// OnApply (@0x140fafbd0, uiugccubenoticedialog.cpp:75-97): the text of m_textMessage and the value of m_sliderDistance kept
    /// (m_strMessage / m_nDistance, a refused word included); a refused word shows its notice and keeps the box; else HomeAction
    /// 0xc / 1 with the cube, text and distance, and the box closes.
    /// </summary>
    public void Apply(string text, int distance)
    {
        text ??= "";
        Message = text;
        Distance = (byte)distance;
        var (ok, msg) = Check(text);
        if (!ok) { Notice(msg); return; }
        Send(new HomeActionCubeNoticeSet(CubeKey, text, (byte)distance));
        if (Host != null) Close();
    }
}
