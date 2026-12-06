using Ms2.Quest;

namespace Ms2.Ui;

/// <summary>
/// The name change item's answer in a field: CSceneStateGame::OnCharacterList @0x141731b20 (scenestategame.cpp:6509-6529) reads
/// the mode byte and, for mode 7, the result; result 1 sets DAT_143ab284b (the login dialog reuses the last typed id and
/// password), sends RequestQuitAndDisconnect, switches to the login scene (FUN_1417e25a0(0x6200009)) and shows common string
/// 0x27 with the "startbypass" tag (FUN_140d73bc0(0x27, 0, 0, DAT_143ae79f0)). Its OK is UIMessageBox::HandleStartbypassButton
/// @0x1419fb500 (uimessagebox.cpp:1241-1262): in the login scene, with a BypassKey kept (DAT_143ab2858, networkservice.cpp:892)
/// the login dialog's HandleMessageBoxResult(0) logs in again; with none the 0x20f box of common string 0xd28.
/// STILL-OPEN: this client keeps no BypassKey (LiveSession.Session.cs), so the OK always takes the second branch, and the login
/// dialog does not reuse the last typed id and password (DAT_143ab284b, uilogindialog.cpp:224-228). Neither server sends
/// BypassKey, so the first branch never runs. Without it the client clears DAT_143ab284b only on a cancel
/// (uilogindialog.cpp:432, uiserverlistdialog.cpp:731). The clear in CSceneStateMulti::vfunc_1 (scenestatemulti.cpp:478) needs
/// DAT_143ab285c, which only the dialog's HandleMessageBoxResult(0) sets (uilogindialog.cpp:427), and nothing on this path
/// calls that. A port would make every later login from the dialog send the old id and password, whatever was typed.
/// </summary>
public static class FieldRenameQuit
{
    /// <summary>DAT_143ae79f0 (scenestategame.cpp:1181).</summary>
    public const string Tag = "startbypass";
    /// <summary>s_change_charname_disconnect.</summary>
    public const int NoticeStringId = 0x27;
    /// <summary>s_socket_error_common, the 0x20f box's argument (uimessagebox.cpp:1256).</summary>
    public const int SocketErrorStringId = 0xd28;

    /// <summary>OnCharacterList's switch: only mode 7 with result 1 quits (every other mode and result does nothing).</summary>
    public static bool Quits(byte mode, int result) => mode == 7 && result == 1;

    /// <summary>The OK's box without a BypassKey: FormatStringId(0x20f, GetStringCommon(0xd28)).</summary>
    public static string NoBypassKeyText(System.Func<int, string> commonById) =>
        ClientFormat.Format(commonById(DisconnectNotice.DisconnectFormatId) ?? "", commonById(SocketErrorStringId) ?? "");
}
