using System;
using Godot;
using Ms2.Formats.World;

namespace Ms2Godot;

/// <summary>
/// The field's point and spot lights (FieldLightSet: the xblock's PointLight / SpotLight entities) for the shaders: their
/// values as vec4 global shader parameters, six per light (ms2_lights.gdshaderinc's layout, ms2_l&lt;light&gt;_&lt;row&gt;), and
/// their count. The shaders evaluate the client's light fragments from them; each field draw masks out the lights the client does not attach to it
/// (FieldBuilder, ms2_light_off), and characters take every light. No Godot light nodes.
/// <para>Colours are times the dimmer as the light entity gives it, times the HDR light scale: MS2LightService::
/// HandleEntityEnterWorld @0x1414c08e0 (ms2lightservice.cpp:407-435) raises every entering light's dimmer by 1.1 unless HDR
/// and the post-processing step 3 are on, and SetHdr (gameoptionstruct.cpp:2081-2090) rescales every stored light through
/// ScaleLightIntensity @0x1414c0820 (ms2lightservice.cpp:395-403; GraphicGates.LightDimmerScale). Effect lights are light
/// entities too (CLightEffect adds an "EffectPointLight", lighteffectparam.cpp:363-377), so they take the scale as well
/// (FieldLightSet.PutColourRows). A rescale only rewrites colours: OnPropertyUpdate (ms2lightservice.cpp:218-232) relights
/// on Position and Rotation only, so the receivers stay as picked. STILL-OPEN: the client's first pick at field enter may
/// see the scaled dimmer (FieldLightSet.PriorityFor's intensity term); here it is made with the entities' own dimmers.</para>
/// <para>No shadow maps: a light with CastShadows gets an NiShadowGenerator at the map-object shadow level
/// (LightService::UpdateShadowCaster, LightService.cpp:889-918; MS2LightService::UpdateLightShadow,
/// ms2lightservice.cpp:356-385). STILL-OPEN: those point and spot shadows (31 light entities set CastShadows).</para>
/// </summary>
public static class FieldLights
{
    /// <summary>Rows (vec4 globals) per light.</summary>
    const int Rows = 6;
    /// <summary>The light mask is a float instance uniform: 24 bits are exact.</summary>
    const int MaxLights = 24;

    static FieldLightSet current;
    /// <summary>The HDR light scale every light's dimmer is times (GraphicGates.LightDimmerScale).</summary>
    static float scale = 1;
    /// <summary>The field's own lights' extra dimmer factor (the day and night cycle's lamps at night, Field.DayNight); 1 otherwise.
    /// Effect lights keep theirs.</summary>
    static float fieldBoost = 1;
    /// <summary>The night lamp lights' dimmer factor (FieldLight.Night, the cycle's night share); 0 until the cycle sets it.</summary>
    static float nightLamps;
    /// <summary>The rows as the shaders should see them: row r of light i at (r * MaxLights + i) * 4.</summary>
    static readonly float[] data = new float[MaxLights * Rows * 4];
    /// <summary>The rows as last set on the globals (all 0 at start, as project.godot declares them).</summary>
    static readonly float[] sent = new float[MaxLights * Rows * 4];
    static readonly StringName[] rowNames = RowNames();
    static readonly StringName countName = "ms2_light_count";

    /// <summary>Sets the field's lights, each dimmer times <paramref name="dimmerScale"/>; returns how many. There are rows for
    /// as many lights as the light mask holds (<see cref="MaxLights"/>), and only the rows that changed are set, so an effect
    /// light that starts or ends only rewrites its own (<see cref="Refresh"/>): nothing is set per frame.</summary>
    public static int Add(FieldLightSet set, float dimmerScale)
    {
        scale = dimmerScale;
        fieldBoost = 1;
        nightLamps = 0;
        int n = Math.Min(set?.Lights.Count ?? 0, MaxLights);
        if (set != null && set.Lights.Count > MaxLights) GD.PushWarning($"field lights: {set.Lights.Count} lights, using the first {MaxLights}");
        current = set;
        Array.Clear(data);
        for (int i = 0; i < n; i++) PutLight(i, set.Lights[i], scale * (set.Lights[i].Night ? nightLamps : 1));
        Publish(n);
        return n;
    }

    /// <summary>Drops the field's light set (a field change: the next field's Add comes only after its build). Effect lights
    /// started until then get null and are tried again (CombatLayer, RegionSkills), so none lands in the old field's set.
    /// <paramref name="set"/>: only when it is still the current one (a field leaving after the next one's Add keeps that).</summary>
    public static void Clear(FieldLightSet set = null)
    {
        if (set == null || current == set) current = null;
    }

    /// <summary>Starts an effect light at a client-space place (CLightEffect, FieldLightSet.StartEffect); null when the field has
    /// no free slot. Its rows set once, at the start.</summary>
    public static FieldLight Start(EffectLightParam p, Ms2.Formats.Model.Vec3 position)
    {
        if (current == null) return null;
        var l = current.StartEffect(p, position);
        if (l != null) Refresh();
        return l;
    }

    /// <summary>Ends an effect light: its slot goes dark and free. Its rows set once, at the end.</summary>
    public static void End(FieldLight l)
    {
        if (current == null || l == null) return;
        current.EndEffect(l);
        Refresh();
    }

    /// <summary>An effect light's dimmer changed (CLightEffect::vfunc_10, lighteffectparam.cpp:451-456: its own or 0). Its
    /// colour rows set once.</summary>
    public static void SetDimmer(FieldLight l, float dimmer)
    {
        if (current == null || l == null || l.Dimmer == dimmer) return;
        l.Dimmer = dimmer;
        Refresh();
    }

    /// <summary>ScaleLightIntensity @0x1414c0820 (ms2lightservice.cpp:395-403): every light's own dimmer times
    /// <paramref name="dimmerScale"/>. Rewrites the field lights' and the effect lights' colour rows.</summary>
    public static void Rescale(float dimmerScale)
    {
        scale = dimmerScale;
        if (current == null) return;
        int n = Math.Min(current.Lights.Count, MaxLights);
        for (int i = 0; i < n; i++) PutLight(i, current.Lights[i], scale * (current.Lights[i].Night ? nightLamps : fieldBoost));
        Refresh();
    }

    /// <summary>Sets the field's own lights' extra dimmer factor (<see cref="fieldBoost"/>) and the night lamp lights'
    /// (<see cref="nightLamps"/>); unchanged ones do nothing.</summary>
    public static void SetDayNight(float boost, float night)
    {
        if (fieldBoost == boost && nightLamps == night) return;
        fieldBoost = boost;
        nightLamps = night;
        Rescale(scale);
    }

    /// <summary>Rewrites the effect lights' rows and the count: the field's lights keep theirs.</summary>
    static void Refresh()
    {
        int n = Math.Min(current.Lights.Count, MaxLights), top = n;
        for (int i = 0; i < current.Effects.Length; i++)
        {
            var l = current.Effects[i];
            if (l == null) { ClearLight(n + i); continue; }
            PutLight(n + i, l, scale);
            top = n + i + 1;
        }
        Publish(top);
    }

    static void PutLight(int i, FieldLight l, float scale)
    {
        var pos = FieldBuilder.ToGodotPoint(l.Position);
        var dir = FieldBuilder.ToGodotPoint(l.Direction).Normalized();
        float dim = l.Dimmer * scale;
        bool ambient = l.Ambient[0] * dim != 0 || l.Ambient[1] * dim != 0 || l.Ambient[2] * dim != 0;
        const int w = MaxLights;
        Put(data, w, i, 0, pos.X, pos.Y, pos.Z, (l.Spot ? 1 : 0) + (ambient ? 2 : 0));
        FieldLightSet.PutColourRows(data, w, i, l, scale);
        Put(data, w, i, 4, dir.X, dir.Y, dir.Z, l.OuterCos);
        Put(data, w, i, 5, l.InnerCos, l.Exponent, 0, 0);
    }

    /// <summary>A free slot below the highest used one: no colour, so it adds nothing.</summary>
    static void ClearLight(int i)
    {
        for (int row = 0; row < Rows; row++) Put(data, MaxLights, i, row, 0, 0, 0, 0);
        Put(data, MaxLights, i, 1, 0, 0, 0, 1);
    }

    static StringName[] RowNames()
    {
        var names = new StringName[MaxLights * Rows];
        for (int i = 0; i < MaxLights; i++)
            for (int r = 0; r < Rows; r++) names[r * MaxLights + i] = new StringName($"ms2_l{i}_{r}");
        return names;
    }

    /// <summary>Sets the rows that changed since the last call, and the count.</summary>
    static void Publish(int count)
    {
        for (int k = 0; k < rowNames.Length; k++)
        {
            int o = k * 4;
            if (data[o] == sent[o] && data[o + 1] == sent[o + 1] && data[o + 2] == sent[o + 2] && data[o + 3] == sent[o + 3]) continue;
            Array.Copy(data, o, sent, o, 4);
            RenderingServer.GlobalShaderParameterSet(rowNames[k], new Vector4(data[o], data[o + 1], data[o + 2], data[o + 3]));
        }
        RenderingServer.GlobalShaderParameterSet(countName, (float)count);
    }

    static void Put(float[] data, int w, int light, int row, float x, float y, float z, float a)
    {
        int o = (row * w + light) * 4;
        data[o] = x; data[o + 1] = y; data[o + 2] = z; data[o + 3] = a;
    }
}
