namespace Ms2.Formats.Nif;

/// <summary>
/// The references between the blocks of one file: who holds whom (nif.xml's "Ref"; its "Ptr" only points back). The readers of a model
/// follow them from the top down, a chain of controllers to its end and a node's children in themselves, and trust that they come to an
/// end. The game's own files always do; one with changed bytes may hold itself, or name the same block again and again.
/// </summary>
sealed class NifGraph
{
    /// <summary>What following every reference of a file costs: the longest way down, and the blocks and bytes met when a block that is
    /// held twice is met twice.</summary>
    internal readonly record struct Cost(int Depth, long Blocks, long Bytes);

    // the largest of the game's own files: 29 deep, 4,976 blocks and 33 MB met
    internal const int MaxDepth = 128;
    internal const long MaxBlocks = 100_000, MaxBytes = 256L << 20;

    /// <summary>The blocks and the structs one file may have: each is a table of its fields, much larger than its bytes. The game's own
    /// files have at most 3,516 and 8,793.</summary>
    internal const int MaxFileBlocks = 65_536, MaxStructs = 262_144;
    internal int Structs { get; private set; }

    int blocks;
    int[] from = new int[64], to = new int[64];
    int count;
    int block;

    /// <summary>The file has so many blocks.</summary>
    public void Of(int blocks)
    {
        if (blocks > MaxFileBlocks) throw new InvalidDataException($"{blocks} blocks");
        this.blocks = blocks;
    }

    /// <summary>The block whose fields are read next.</summary>
    public void At(int i) => block = i;

    /// <summary>One more struct is read.</summary>
    public void Struct() { if (++Structs > MaxStructs) throw new InvalidDataException($"more than {MaxStructs} structs"); }

    /// <summary>A reference of the block, -1 for none.</summary>
    public void Ref(long target)
    {
        if (!Names(target)) return;
        if (count == from.Length) { Array.Resize(ref from, count * 2); Array.Resize(ref to, count * 2); }
        from[count] = block;
        to[count++] = (int)target;
    }

    /// <summary>Whether a reference names a block; one that names none and is not -1 is no file of the game's.</summary>
    public bool Names(long target)
    {
        if (target >= blocks || target < -1) throw new InvalidDataException($"block {block} names block {target} of {blocks}");
        return target >= 0;
    }

    /// <summary>Refuses a file whose references never end or cost more than any model's.</summary>
    public Cost Check(IReadOnlyList<(int start, int len)> spans)
    {
        var cost = Measure(spans);
        if (cost.Depth > MaxDepth || cost.Blocks > MaxBlocks || cost.Bytes > MaxBytes)
            throw new InvalidDataException($"its blocks hold each other {cost.Depth} deep, {cost.Blocks} blocks and {cost.Bytes} bytes in all");
        return cost;
    }

    internal Cost Measure(IReadOnlyList<(int start, int len)> spans)
    {
        // the references of each block together, and how many name it
        var first = new int[blocks + 1];
        var held = new int[blocks];
        for (int i = 0; i < count; i++) { first[from[i] + 1]++; held[to[i]]++; }
        for (int i = 0; i < blocks; i++) first[i + 1] += first[i];
        var next = new int[count];
        var fill = first.AsSpan(0, blocks).ToArray();
        for (int i = 0; i < count; i++) next[fill[from[i]]++] = to[i];

        // a block after all that hold it; one that is never reached holds itself
        var order = new int[blocks];
        var depth = new int[blocks];
        var times = new double[blocks];             // a number of ways may pass any integer
        int known = 0, deepest = 0;
        double all = 0, bytes = 0;
        for (int i = 0; i < blocks; i++) if (held[i] == 0) { order[known++] = i; times[i] = 1; depth[i] = 1; }
        for (int k = 0; k < known; k++)
        {
            int b = order[k];
            all += times[b];
            bytes += times[b] * spans[b].len;
            deepest = Math.Max(deepest, depth[b]);
            for (int i = first[b]; i < first[b + 1]; i++)
            {
                int t = next[i];
                times[t] += times[b];
                depth[t] = Math.Max(depth[t], depth[b] + 1);
                if (--held[t] == 0) order[known++] = t;
            }
        }
        if (known < blocks) throw new InvalidDataException("a block holds itself");
        return new(deepest, all < long.MaxValue ? (long)all : long.MaxValue, bytes < long.MaxValue ? (long)bytes : long.MaxValue);
    }
}
