using Ms2.Net.Packets;

namespace Ms2Godot.Net;

public partial class LiveSession
{
    /// <summary>
    /// UserConditionEvent (KMS 0xBD, GMS2 0xBF; CSceneStateGame's case, scenestategame.cpp:1785): the system mail notify dialog's
    /// FUN_1412a53e0. Its table (CUserConditionEventData, userConditionEvent.xml) and the game rule's user condition texts are set first.
    /// </summary>
    void OnUserConditionEvent(UserConditionEventPacket p)
    {
        var dlg = SystemMailNotify;
        dlg.Table ??= CaptionTables().UserConditionEvents;
        dlg.UserConditionText = UserConditions.Get;
        dlg.OnPacket(p);
        Godot.GD.Print($"live: UserConditionEvent mode {p.Mode} id {p.Id}: shown={dlg.Shown} pending={dlg.Pending} noticed={dlg.Noticed}");
        UserConditionEventReceived?.Invoke(p);
    }
}
