using Maple2.PacketLib.Tools;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;

namespace Ms2.Ui.Guide;

/// <summary>
/// The Ui part of a Trigger packet (RecvOp 0x4E), type 9: CTriggerService::FUN_1418627c0 (@0x1418627c0,
/// triggerservice.cpp:631-672) reads a u8 sub (<see cref="TriggerObjects.ReadUi"/>). Sub 1 (AddGuideTrigger @0x141863df0,
/// :1006-1011) adds a guide trigger of type 0x15 (ServerTriggerEvent) with the id. Sub 2 (FUN_141863cc0, :986-995) calls the
/// guide event pane's (UIGuideEvent 0x4e53) ShowSummary with the entity, the text and the duration in ms; sub 3
/// (FUN_141863d80, :997-1004) HideSummary. Without the pane (FindGuideEvent gives 0) they do nothing. Subs 4 and 5
/// (FUN_141863b70, StopCutScene) go to the cut scene movie (<see cref="CutSceneMovie"/>). Sub 0xa (FUN_1418642e0, :1072-1083)
/// turns the own pc to the point's z as its target yaw (PCBase::SetTargetYaw) and, when <see cref="TriggerUiCommand.Move"/>
/// (bImmediate) is set, snaps rotation at once (PCBase::vfunc_21, gameobject.cpp:417). Sub 0xb (FUN_1418643c0, :1086-1097)
/// turns the own pc to face the given point (PCBase::LookAtPoint, pcbase.cpp:1352-1388), snapping when the flag is set.
/// Subs 7 and 8 put the
/// own pc in StateTriggerEmotion (0x35, <see cref="TriggerEmotion"/>) through the host's hook: sub 7 (FUN_141863e50
/// @0x141863e50, :1013-1031), the list of names played once (mode 0, flag 0, value 0, vfunc_59 bForce 0); sub 8
/// (FUN_141864010 @0x141864010, :1033-1050), the one name replayed until the duration in ms has passed (mode 1, the flag
/// and the duration read, bForce 1). Without a local player the client reads no more and does nothing. Sub 9
/// (FUN_1418641e0 @0x1418641e0, :1052-1068) is the face emotion of the object of that id, a pc or an npc
/// (<see cref="FaceEmotion.Trigger"/>), through the host's hook. Sub 0xc (CTriggerService::OnTypingGame @0x141863030,
/// triggerservice.cpp:769) starts the typing game (UITypingGameDialog 0x4f89, uitypinggamedialog.cpp) with the digit count
/// and limit in ms through the host's hook.
/// </summary>
public static class TriggerGuide
{
    public const byte ShowSummary = TriggerObjects.UiShowSummary, HideSummary = TriggerObjects.UiHideSummary,
        StartMovie = TriggerObjects.UiStartMovie, StopMovie = TriggerObjects.UiStopMovie,
        EmotionList = TriggerObjects.UiEmotions, EmotionTimed = TriggerObjects.UiEmotion, Face = TriggerObjects.UiFaceEmotion,
        TypingGame = TriggerObjects.UiTypingGame;

    /// <summary>
    /// Applies a Trigger packet's body if its type is the Ui type (<see cref="TriggerObjects.Ui"/>, after
    /// <see cref="TriggerObjects.ClientType"/>), returning whether it was; a packet of another type is left to the
    /// field's trigger objects. <paramref name="guide"/> takes sub 1 (null: the session's, <see cref="GuideManager.Current"/>);
    /// <paramref name="turnTo"/> gets sub 0xa's yaw (MS2 Z rotation, degrees); <paramref name="emotion"/> is the own pc's
    /// vfunc_59(0x35) for subs 7 and 8, null without a local player; <paramref name="face"/> gets sub 9's object id and
    /// name; <paramref name="typingGame"/> gets sub 0xc's digit count and time limit in ms; <paramref name="unapplied"/> gets
    /// every sub this does not apply.
    /// </summary>
    public static bool Apply(byte[] body, ProtocolProfile profile, IGuideEventPane pane, CutSceneMovie movie = null,
        GuideManager guide = null, System.Action<float> turnTo = null, System.Action<TriggerUiCommand> unapplied = null,
        System.Action<TriggerEmotionData> emotion = null, System.Action<int, string> face = null,
        System.Action<float> snapRotZ = null, System.Action<System.Numerics.Vector3, bool> lookAt = null,
        System.Action<int, int> typingGame = null)
    {
        var r = new ByteReader(body);
        if (r.Available < 1 || TriggerObjects.ClientType(r.ReadByte(), profile) != TriggerObjects.Ui) return false;
        var c = TriggerObjects.ReadUi(r);
        switch (c.Sub)
        {
            case TriggerObjects.UiGuideTrigger:
                (guide ?? GuideManager.Current)?.AddTrigger(GuideTrigger.ServerTriggerEvent, c.Id, 0);
                break;
            case ShowSummary:
                pane?.ShowSummary(c.Id, c.Value, c.Duration);
                break;
            case HideSummary:
                pane?.HideSummary(c.Id);
                break;
            case StartMovie:
                movie?.Start(c.Path, c.Id);
                break;
            case StopMovie:
                movie?.StopIfCutScene(c.Id);   // StopCutScene @0x141863c50
                break;
            case EmotionList when emotion != null:
                emotion(new TriggerEmotionData(c.Emotions, 0, 0, 0, false));
                break;
            case EmotionTimed when emotion != null:
                emotion(new TriggerEmotionData(c.Emotions, 1, c.Flag, c.Value, true));
                break;
            case Face when face != null:
                face(c.Id, c.Text);
                break;
            case TriggerObjects.UiTurn when turnTo != null:
                turnTo(c.Point.Z);
                if (c.Move)
                {
                    if (snapRotZ != null) snapRotZ(c.Point.Z);
                    else unapplied?.Invoke(c);
                }
                break;
            case TriggerObjects.UiLookAt when lookAt != null:
                lookAt(c.Point, c.Move);
                break;
            case TypingGame when typingGame != null:
                typingGame(c.Id, c.Value);
                break;
            default:
                unapplied?.Invoke(c);
                break;
        }
        return true;
    }

    /// <summary>
    /// PCBase::LookAtPoint / SetLookDirection (@0x14166d2d0 / @0x14166d430, pcbase.cpp:1352-1388):
    /// computes the normalized MS2 Z yaw in [0, 360) facing from <paramref name="fromMs2"/> toward
    /// <paramref name="targetMs2"/> (forward = (sin z, -cos z) in MS2 XY). Returns null if horizontally coincident.
    /// </summary>
    public static float? LookAtYawDeg(System.Numerics.Vector3 fromMs2, System.Numerics.Vector3 targetMs2)
    {
        float dx = targetMs2.X - fromMs2.X;
        float dy = targetMs2.Y - fromMs2.Y;
        if (dx * dx + dy * dy < 1e-6f) return null;
        float deg = MathF.Atan2(dx, -dy) * (180f / MathF.PI);
        return LocalCameraSetup.NormalizeDegrees(deg);
    }
}
