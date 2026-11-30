namespace Ms2.Ui;

/// <summary>
/// The effect host of a pc whose kept effects belong to one field's effect layer: the field's region skill node numbers its
/// kept ids again in each field, so an id kept in one field names another effect, or none, in the next. A spawn takes the
/// layer it spawned in; a remove stops an id only in that layer, and skips a 0 id (nothing spawned, CEffectService::FUN_1411a6060
/// finds no effect). It is the scope check the own swim dash and mount effects make; another pc lives inside one field and its
/// face's effects are removed by the next play or its teardown (PCBase::ClearEffects, pcbase.cpp:3581-3589, :830), which may
/// come after a field change.
/// The face clears all its ids before it spawns new ones (<see cref="FaceEmotion.Play"/>), so one layer per host holds for
/// every id the host has given out and not yet removed.
/// </summary>
public sealed class FieldScopedEffects
{
    readonly Func<string, int> spawn;
    readonly Action<int> stop;
    readonly Func<object> layerNow;
    object layer;

    /// <param name="spawn">FUN_1411a49c0 on the pc: the kept id, 0 when nothing spawned.</param>
    /// <param name="stop">FUN_1411a6060: the kept effect stops at once.</param>
    /// <param name="layerNow">The field's effect layer now (null without one).</param>
    public FieldScopedEffects(Func<string, int> spawn, Action<int> stop, Func<object> layerNow)
    {
        this.spawn = spawn;
        this.stop = stop;
        this.layerNow = layerNow;
        Host = (Spawn, Remove);
    }

    /// <summary>The pair <see cref="FaceEmotion.EffectHost"/> takes.</summary>
    public (Func<string, int> Spawn, Action<int> Remove) Host { get; }

    public int Spawn(string file)
    {
        int id = spawn(file);
        if (id != 0) layer = layerNow();
        return id;
    }

    public void Remove(int id)
    {
        if (id == 0 || layer == null || !ReferenceEquals(layer, layerNow())) return;
        stop(id);
    }
}
