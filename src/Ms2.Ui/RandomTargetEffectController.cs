using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>Field-side effect ownership for <see cref="RandomTargetEffectController"/> (CRandomTargetEffect, randomtargeteffect.cpp:140-235).</summary>
public interface IRandomTargetEffectHost
{
    void Create(int objectId, string effectName);
    void SetVisible(int objectId, bool visible);
    void Destroy(int objectId);
}

/// <summary>
/// CRandomTargetEffectController (@0x140aab420-0x140aabd00, randomtargeteffect.cpp:253-380; WorldService::FUN_141bdad00,
/// worldservice_1.cpp:8894-8924): drives Trigger types 0x17 (sequence, 300 ms step), 0x18 (flicker, 100 ms step) and 0x19 (stop).
/// </summary>
public sealed class RandomTargetEffectController
{
    public const uint SequenceIntervalMs = 300;
    public const uint FlickerIntervalMs = 100;

    readonly List<int> idsA = new();      // m_aIdsA
    readonly List<int> idsB = new();      // m_aIdsB
    string effectA = "";                  // m_strEffectA
    string effectB = "";                  // m_strEffectB
    uint tick;                            // m_nTick
    bool toggle;                          // m_bToggle
    int index;                            // m_nIndex
    int mode;                             // m_nMode: 0 idle, 1 sequence, 2 flicker

    public IRandomTargetEffectHost Host { get; set; }
    public int Mode => mode;
    public int Index => index;
    public bool Toggle => toggle;
    public IReadOnlyList<int> SequenceIds => idsA;
    public IReadOnlyList<int> FlickerIds => idsB;
    public string SequenceEffect => effectA;
    public string FlickerEffect => effectB;

    /// <summary>Dispatches a parsed 0x17/0x18/0x19 Trigger packet (WorldService::FUN_141bdad00, worldservice_1.cpp:8894-8924).</summary>
    public void Apply(TriggerRandomTargetEffect cmd, uint nowMs)
    {
        switch (cmd.ClientType)
        {
            case TriggerObjects.RandomTargetSequence:
                StartSequence(cmd.ObjectIds, cmd.EffectName, nowMs);
                break;
            case TriggerObjects.RandomTargetFlicker:
                StartFlicker(cmd.ObjectIds, cmd.EffectName, nowMs);
                break;
            case TriggerObjects.RandomTarget3:
                Stop(nowMs);
                break;
        }
    }

    /// <summary>CRandomTargetEffectController::StartSequence (@0x140aab5b0, randomtargeteffect.cpp:277-294).</summary>
    public void StartSequence(IReadOnlyList<int> objectIds, string effectName, uint nowMs)
    {
        if (Host != null)
        {
            for (int i = 0; i < idsA.Count; i++)
            {
                Host.SetVisible(idsA[i], false);
                Host.Destroy(idsA[i]);
            }
        }
        idsA.Clear();
        if (objectIds != null)
            for (int i = 0; i < objectIds.Count; i++) idsA.Add(objectIds[i]);
        effectA = effectName ?? "";
        if (Host != null)
        {
            for (int i = 0; i < idsA.Count; i++)
            {
                Host.Create(idsA[i], effectA);
                Host.SetVisible(idsA[i], false);
            }
        }
        tick = nowMs;
        toggle = false;
        mode = 1;
        index = 0;
    }

    /// <summary>CRandomTargetEffectController::StartFlicker (@0x140aab720, randomtargeteffect.cpp:297-320).</summary>
    public void StartFlicker(IReadOnlyList<int> objectIds, string effectName, uint nowMs)
    {
        if (Host != null)
        {
            for (int i = 0; i < idsB.Count; i++)
            {
                Host.SetVisible(idsB[i], false);
                Host.Destroy(idsB[i]);
            }
        }
        idsB.Clear();
        if (objectIds != null)
            for (int i = 0; i < objectIds.Count; i++) idsB.Add(objectIds[i]);
        effectB = effectName ?? "";
        if (Host != null)
        {
            for (int i = 0; i < idsA.Count; i++) Host.SetVisible(idsA[i], false);
            for (int i = 0; i < idsB.Count; i++)
            {
                Host.Create(idsB[i], effectB);
                Host.SetVisible(idsB[i], false);
            }
        }
        tick = nowMs;
        toggle = false;
        mode = 2;
        index = 0;
    }

    /// <summary>CRandomTargetEffectController::Stop (@0x140aab950, randomtargeteffect.cpp:323-339).</summary>
    public void Stop(uint nowMs)
    {
        if (Host != null)
        {
            for (int i = 0; i < idsA.Count; i++)
            {
                Host.SetVisible(idsA[i], false);
                Host.Destroy(idsA[i]);
            }
            for (int i = 0; i < idsB.Count; i++)
            {
                Host.SetVisible(idsB[i], false);
                Host.Destroy(idsB[i]);
            }
        }
        Reset();
        tick = nowMs;
        toggle = false;
        mode = 0;
        index = 0;
    }

    /// <summary>CRandomTargetEffectController::Reset (@0x140aab530, randomtargeteffect.cpp:265-274).</summary>
    public void Reset()
    {
        idsA.Clear();
        effectA = "";
        idsB.Clear();
        effectB = "";
        tick = 0;
        toggle = false;
        mode = 0;
        index = 0;
    }

    /// <summary>CRandomTargetEffectController::Update (@0x140aaba50, randomtargeteffect.cpp:342-380).</summary>
    public void Update(uint nowMs)
    {
        if (mode == 0) return;

        if (mode == 1 && unchecked(nowMs - tick) > SequenceIntervalMs)
        {
            toggle = !toggle;
            tick = nowMs;
            if (Host != null)
            {
                for (int i = 0; i < idsA.Count; i++)
                {
                    Host.SetVisible(idsA[i], false);
                    if (i == index) Host.SetVisible(idsA[i], true);
                }
            }
            index++;
            if (index >= idsA.Count) index = 0;
        }
        if (mode == 2 && unchecked(nowMs - tick) > FlickerIntervalMs)
        {
            toggle = !toggle;
            tick = nowMs;
            if (Host != null)
            {
                for (int i = 0; i < idsB.Count; i++) Host.SetVisible(idsB[i], true);
            }
        }
    }
}
