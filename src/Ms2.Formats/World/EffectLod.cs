namespace Ms2.Formats.World;

/// <summary>
/// The effect level of detail: the Graphics option's effect step (CEffectService m_unk_188, FUN_1411a8880 clamps it to 1..3,
/// effectservice.cpp:2151-2155; 3 from the service's constructor, :1209) and what reads it.
/// <list type="bullet">
/// <item>A nif effect's parts: CNifEffect::FUN_14154cf20 (nifeffectparam.cpp:1231-1257) walks the loaded model and culls
/// every object whose UserPropBuffer holds "Eff_LOD=n" with n above the step (<see cref="Culls"/>).</item>
/// <item>A part's xml attribute lodSkipLevel (CEffectParam::vfunc_1, effectservice.cpp:644): a nif part above the step is not
/// made (CNifEffect::vfunc_3, nifeffectparam.cpp:768-771; <see cref="PartSkipped"/>).</item>
/// <item>The swoosh and ribbon sampling (EffectStripParam.SwooshShape).</item>
/// </list>
/// </summary>
public static class EffectLod
{
    public const int Min = 1, Max = 3;

    static volatile int step = Max;

    /// <summary>The service's step (1..3).</summary>
    public static int Step => step;

    /// <summary>How many times the step was set to a value other than the one in use (a test reads that a change arrived).</summary>
    public static int Changes { get; private set; }

    /// <summary>Raised after the step changed, on the thread that set it (the main thread). A reader that needs no per-frame test
    /// (EffectNif's model-only parts) culls from it.</summary>
    public static event System.Action StepChanged;

    /// <summary>CEffectService::FUN_1411a8880(n): the step, clamped to 1..3.</summary>
    public static void Set(int n)
    {
        int s = System.Math.Clamp(n, Min, Max);
        bool changed = s != step;
        if (changed) Changes++;
        step = s;
        if (changed) StepChanged?.Invoke();
    }

    /// <summary>The user property text the walk reads (FUN_14154cf20, :1243-1246): the text after the first "Eff_LOD=" (case
    /// counts, std::string::find) through atoi, 0 without the key.</summary>
    public static int Parse(string userProp)
    {
        if (userProp == null) return 0;
        int at = userProp.IndexOf("Eff_LOD=", System.StringComparison.Ordinal);
        return at < 0 ? 0 : Atoi(userProp, at + 8);
    }

    /// <summary>C atoi: leading white space, an optional sign, then digits; 0 when none follow.</summary>
    static int Atoi(string s, int i)
    {
        while (i < s.Length && (s[i] == ' ' || (s[i] >= '\t' && s[i] <= '\r'))) i++;
        bool neg = false;
        if (i < s.Length && (s[i] == '+' || s[i] == '-')) neg = s[i++] == '-';
        long v = 0;
        for (; i < s.Length && s[i] >= '0' && s[i] <= '9'; i++) v = v * 10 + (s[i] - '0');
        return (int)(neg ? -v : v);
    }

    /// <summary>The walk's test (FUN_14154cf20, :1250-1252): an object tagged <paramref name="lod"/> is culled at the step
    /// <paramref name="level"/> when the step is below the tag. Tag 0 (none) or less never culls.</summary>
    public static bool Culls(int lod, int level) => level < lod;

    /// <summary>CNifEffect::vfunc_3's lodSkipLevel test (nifeffectparam.cpp:768-771): a part with a level above the step is not made.</summary>
    public static bool PartSkipped(int lodSkipLevel, int level) => lodSkipLevel > 0 && lodSkipLevel > level;
}
