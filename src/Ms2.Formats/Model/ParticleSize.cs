namespace Ms2.Formats.Model;

/// <summary>The grow and shrink ramps of a particle's size (NiPSSimulatorKernelHelpers::UpdateParticleSize,
/// NiPSSimulatorKernelHelpers.inl:30-52). A particle of the grow generation younger than Grow Time grows as age / Grow Time;
/// one of the shrink generation with less than Shrink Time left shrinks as time left / Shrink Time; the size takes the
/// smaller of the two, not their product, so a short life whose ramps overlap still reaches min(...) and not the product.
/// Floats, like the kernel.</summary>
public static class ParticleSize
{
    /// <summary>The ramp factor (0..1) for a particle of generation gen at age of life.</summary>
    public static float GrowShrink(int gen, float age, float life, float growTime, float shrinkTime, int growGen, int shrinkGen)
    {
        float grow = 1f;
        if (gen == growGen && age < growTime && growTime > 0f) grow = age / growTime;
        float shrink = 1f, left = life - age;
        if (left < 0f) left = 0f;                    // a particle past its life (drawn once at its end) stays at 0, not flipped
        if (gen == shrinkGen && left < shrinkTime && shrinkTime > 0f) shrink = left / shrinkTime;
        return shrink > grow ? grow : shrink;
    }
}
