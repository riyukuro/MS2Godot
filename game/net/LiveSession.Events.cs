using System;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;

namespace Ms2Godot.Net;

/// <summary>The event bundle's packets and game rule contexts: TaskEvent (CSceneStateGame::FUN_141736240 @0x141736240) and the snowman context.</summary>
public partial class LiveSession
{
    /// <summary>The running snowman event (CGameRule::GetSnowman), kept across fields, cleared with a new game scene.</summary>
    public readonly HeldEventContexts<SnowmanEvent> Snowmen = new(e => e.Id);

    /// <summary>The HUD's TaskEvent lines: the message and the running snowman event's title (null without one).</summary>
    public Action<TaskEventMessage, string> TaskEventSink;

    void OnTaskEvent(TaskEventMessage m)
    {
        string title = Snowmen.Current?.Title;
        TaskEventSink?.Invoke(m, title);
        if (LiveCheck) GD.Print($"live: task event type {m.Type} id {m.Id} rank {m.Rank}: {m.Items.Count} items{(m.Notice ? ", notice" : "")}{(m.Type == TaskEventMessage.Snowman ? $" snowman {title ?? "(none)"}" : "")}");
    }
}
