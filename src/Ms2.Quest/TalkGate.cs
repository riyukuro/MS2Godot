namespace Ms2.Quest;

/// <summary>
/// The player-state gate of the talk start (UITalkManager::FUN_141b1fcf0 @0x141b1fcf0, uitalkcinematic.cpp:1403-1436). Past the
/// talking and talk interval tests (<see cref="TalkInterval"/>) the client reads MyPC::GetCurStateId and starts no talk unless
/// the state is 1 (idle), 2 (walk), 0xb (emotion), 0xf (emotion idle) or 0x21 (ride): every other state refuses it, a dead pc,
/// a jump, fall, swim, climb, ladder or rope, a skill, a hold, a stun, another interaction's cast. With no local player the
/// gate does not apply (:1410).
/// The rest of the function is gated elsewhere: the npc's talk ui must be able to open (:1419-1424, each dialog's own
/// vfunc_73: guide limit, content shutdown, a dead pc for the black market; Ms2.Ui.Hud.TalkUiGate), the shop dialog closes
/// first (:1425-1426), the open message boxes are closed (:1427) and FUN_141b218b0 refuses a kind 0x23 npc unless the pc wears
/// a cap whose model moves the head (:1880-1912; Ms2.Ui.Hud.TalkCapCheck).
/// The npc search (WorldService::FindNearestNpc, worldservice_1.cpp:6438) and the npc lookup (FindNpcById) do not look at an
/// npc's death: a dead npc that is still in the field is a talk candidate like any other.
/// </summary>
public static class TalkGate
{
    /// <summary>The own pc's state ids the talk start accepts.</summary>
    public const int StateIdle = 1, StateWalk = 2, StateEmotion = 0xb, StateEmotionIdle = 0xf, StateRide = 0x21;

    /// <summary>The state test of FUN_141b1fcf0 (:1411-1415). <paramref name="state"/> below 0 stands for no local player,
    /// which the client does not test.</summary>
    public static bool StateAllows(int state) =>
        state < 0 || state is StateIdle or StateWalk or StateEmotion or StateEmotionIdle or StateRide;
}
