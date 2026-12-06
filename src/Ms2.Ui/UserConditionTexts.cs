using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>
/// CGameRule's user condition texts (m_488, commonfiles/gamerule.cpp:983-1010): the running GameEventUserCondition events' value ->
/// text map. GameEventUserCondition::OnStart (@0x1403bc870, gameevent.cpp:856) sets the text for a value other than 0
/// (SetUserConditionText, :983); vfunc_6 (@0x1403bc8f0, :866) removes the value (RemoveUserCondition, :993). The manager runs OnStart
/// from Add (GameEventManagerCli::Add, only for an id not held yet), vfunc_6 from Remove and Clear, and Update runs vfunc_6 on the
/// held event and then OnStart on the new one (as CGameEventValueMentoring).
/// </summary>
public sealed class UserConditionTexts
{
    readonly Dictionary<int, UserConditionGameEvent> held = new();
    readonly Dictionary<int, string> texts = new();

    /// <summary>GetUserConditionText (@0x140478020, :1003): the value's text, empty when it has none.</summary>
    public string Get(int value) => texts.TryGetValue(value, out var t) ? t : "";

    void Start(UserConditionGameEvent e) { if (e.Value != 0) texts[e.Value] = e.Text ?? ""; }
    void Stop(UserConditionGameEvent e) => texts.Remove(e.Value);

    /// <summary>One GameEvent message: kinds 0 and 1 add, 2 removes, 3 updates (GameEventManagerCli::Packet0..3, gameeventmanagercli.cpp:131-236).</summary>
    public void Apply(GameEventMessage m)
    {
        switch (m.Kind)
        {
            case 0:
            case 1:
                foreach (var e in m.UserConditionEvents)
                    if (held.TryAdd(e.Id, e)) Start(e);
                break;
            case 2:
                foreach (int id in m.RemovedIds)
                    if (held.Remove(id, out var gone)) Stop(gone);
                break;
            case 3:
                foreach (var e in m.UserConditionEvents)
                {
                    if (held.TryGetValue(e.Id, out var prev)) Stop(prev);
                    held[e.Id] = e;
                    Start(e);
                }
                break;
        }
    }

    /// <summary>GameEventManagerCli::Clear (@0x140ceac00): vfunc_6 on every held event, then the list empties.</summary>
    public void Clear()
    {
        foreach (var e in held.Values) Stop(e);
        held.Clear();
    }
}
