namespace Ms2.Ui;

/// <summary>
/// A nurturing nest pet's states (CubeSpawnObject's state manager, statenurturing.cpp): its idle (StateIdleSpawnObject, state
/// 1) and its interaction (StateInterActionSpawnObject, state 0x19), each with its sub-state (State::m_n10), changed as
/// CStateManager::ChangeState (@0x1417dafa0) does. The pet's animation is <see cref="Anim"/> (CubeSpawnObject::SetAnimState
/// @0x140a4f2b0, its m_mapAnim names in <see cref="AnimName"/>) and its talk balloon <see cref="Balloon"/>
/// (FUN_140a4f3f0 @0x140a4f3f0, which shows only when <see cref="Gate"/> holds).
/// </summary>
public sealed class NurturingPetStates
{
    /// <summary>StateIdleSpawnObject::vfunc_1 and StateInterActionSpawnObject::vfunc_1.</summary>
    public const int Idle = 1, Interaction = 0x19;
    /// <summary>The sub-states: idle (the ctor's), full, hungry, eat, play, gift, grow.</summary>
    public const int SubIdle = 0xa2, SubFull = 0xa3, SubHungry = 0xa4, SubEat = 0xa5, SubPlay = 0xa6, SubGift = 0xa7, SubGrow = 0xa8;
    /// <summary>The animation states (CubeSpawnObject's ctor, cubespawnobject.cpp:166-172).</summary>
    public const int AnimIdle = 0x5a, AnimGrow = 0x62, AnimFull = 99, AnimGift = 100, AnimPlay = 0x65, AnimHungry = 0x66, AnimEat = 0x67;
    /// <summary>StateIdleSpawnObject::vfunc_3's balloon interval (m_timer.Check(60000)).</summary>
    public const long BalloonMs = 60000;

    /// <summary>m_mapAnim (cubespawnobject.cpp:166-172): the sequence of an animation state, null for none.</summary>
    public static string AnimName(int anim) => anim switch
    {
        AnimIdle => "Idle_A",
        AnimGrow => "Grow_A",
        AnimFull => "Full_A",
        AnimGift => "Gift_A",
        AnimPlay => "Play_A",
        AnimHungry => "Hungry_A",
        AnimEat => "Eat_A",
        _ => null,
    };

    /// <summary>SetAnimState(n).</summary>
    public Action<int> Anim;
    /// <summary>FUN_140a4f3f0(n): the caller shows it only when the gate holds.</summary>
    public Action<int> Balloon;
    /// <summary>FUN_140a4f690 (@0x140a4f690): the owner tag is the NurturingQuestTag constant and that term tag runs.</summary>
    public Func<bool> Gate = () => false;
    /// <summary>GetTickCountMs2 in milliseconds.</summary>
    public Func<long> Now = () => Environment.TickCount64;

    int idleSub = SubIdle;      // StateIdleSpawnObject's m_n10 (its ctor's 0xa2)
    int interactionSub;         // StateInterActionSpawnObject's m_n10
    long timerLast;             // StateIdleSpawnObject::m_timer.m_nLast (0: the first check fires)

    /// <summary>m_nCur: 0 before the first change.</summary>
    public int State { get; private set; }

    /// <summary>The current state's m_n10.</summary>
    public int Sub => State == Interaction ? interactionSub : State == Idle ? idleSub : 0;

    /// <summary>
    /// CStateManager::ChangeState (statemanager.cpp:291) for the pet's states: the same state, unforced, only takes the sub
    /// (State::vfunc_25 → vfunc_2 when it is not 0); otherwise the old state exits, the new one takes a non-zero sub, then
    /// enters. A state the pet has none of changes nothing.
    /// </summary>
    public void Change(int state, int sub = 0, bool force = false)
    {
        if (state != Idle && state != Interaction) return;
        if (state == State && !force)
        {
            if (sub != 0) SetSub(state, sub);
            return;
        }
        Exit(State);
        State = state;
        if (sub != 0) SetSub(state, sub);
        Enter(state);
    }

    /// <summary>vfunc_2: State::vfunc_2 sets m_n10; the idle's 0xa8 plays Grow and its balloon (@0x140ac1ec0).</summary>
    void SetSub(int state, int sub)
    {
        if (state == Interaction) { interactionSub = sub; return; }
        idleSub = sub;
        if (sub == SubGrow) { Anim?.Invoke(AnimGrow); Balloon?.Invoke(AnimGrow); }
    }

    /// <summary>InteractionAnim: the interaction's animation and balloon of its sub (gift, eat, play), 0 for none.</summary>
    static int InteractionAnim(int sub) => sub switch { SubGift => AnimGift, SubEat => AnimEat, SubPlay => AnimPlay, _ => 0 };

    /// <summary>vfunc_4: StateInterActionSpawnObject's (@0x140ac1ca0) plays its sub's animation; StateIdleSpawnObject's
    /// (@0x140ac1f30) turns idle to full when gated, replays grow, and is full when not gated.</summary>
    void Enter(int state)
    {
        if (state == Interaction)
        {
            int a = InteractionAnim(interactionSub);
            if (a != 0) Anim?.Invoke(a);
            return;
        }
        if (Gate())
        {
            if (idleSub == SubIdle) Full();
            else if (idleSub == SubGrow) { Anim?.Invoke(AnimGrow); Balloon?.Invoke(AnimGrow); }
        }
        else Full();
    }

    /// <summary>vfunc_5: StateInterActionSpawnObject's (@0x140ac1d40) shows its sub's balloon; the idle's does nothing.</summary>
    void Exit(int state)
    {
        if (state != Interaction) return;
        int a = InteractionAnim(interactionSub);
        if (a != 0) Balloon?.Invoke(a);
    }

    void Full()
    {
        idleSub = SubFull;
        Anim?.Invoke(AnimFull);
        Balloon?.Invoke(AnimFull);
    }

    /// <summary>
    /// vfunc_3 (StateIdleSpawnObject @0x140ac2050): every 60 s (the first update at once) the sub's balloon (idle, hungry,
    /// full); then, gated, any sub but grow and full turns full; not gated, any sub but full does.
    /// </summary>
    public void Update()
    {
        if (State != Idle) return;
        long now = Now();
        if (timerLast == 0 || now - timerLast >= BalloonMs)
        {
            timerLast = now;
            switch (idleSub)
            {
                case SubIdle: Balloon?.Invoke(AnimIdle); break;
                case SubHungry: Balloon?.Invoke(AnimHungry); break;
                case SubFull: Balloon?.Invoke(AnimFull); break;
            }
        }
        if (Gate())
        {
            if (idleSub != SubGrow && idleSub != SubFull) Full();
        }
        else if (idleSub != SubFull) Full();
    }

    /// <summary>EndOfSequence (StateIdleSpawnObject @0x140ac21a0): the grow's end makes the sub idle again.</summary>
    public void EndOfSequence()
    {
        if (State == Idle && idleSub == SubGrow) idleSub = SubIdle;
    }
}
