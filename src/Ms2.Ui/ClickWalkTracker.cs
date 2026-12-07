namespace Ms2.Ui;

/// <summary>
/// The click walk's end test, per tick (FUN_140ad3040, mousecontroller.cpp:724-757): cube mode 1 ends the walk (m_nMode 2); the
/// distance to the target grows against the last distance, which is not 0 (the first tick after a click only records it); a
/// growth inside 75 of the target ends the walk (arrived), the growth adds up in every state but 6 (jump) and ends the walk
/// past 15, and it starts again from 0 whenever the distance does not grow.
/// </summary>
public struct ClickWalkTracker
{
    /// <summary>Within this distance a growing distance means the pc has passed the target.</summary>
    public const float ArriveDist = 75f;
    /// <summary>The summed growth that ends the walk.</summary>
    public const float GiveUpGrowth = 15f;

    public float LastDist, Growth;

    /// <summary>A new click.</summary>
    public void Reset() { LastDist = 0; Growth = 0; }

    /// <summary>One tick at <paramref name="dist"/> from the target; true when the walk ends.</summary>
    public bool Step(float dist, bool cubeMode1, bool inJumpState)
    {
        if (cubeMode1) return true;
        if (dist > LastDist && LastDist != 0f)
        {
            if (dist < ArriveDist) return true;
            if (!inJumpState) Growth += dist - LastDist;
            if (Growth > GiveUpGrowth) return true;
        }
        else Growth = 0;
        LastDist = dist;
        return false;
    }
}
