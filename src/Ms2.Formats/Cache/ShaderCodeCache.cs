namespace Ms2.Formats.Cache;

/// <summary>
/// The compiled form (SPIR-V) of the compute shaders the game keeps as text, one file per shader and install: the translation
/// takes 5 to 8 ms a shader on the thread that draws, and was done again at every start. The key holds the whole text, the
/// engine's build and its driver (the engine translates for Vulkan and for Direct3D 12 to different versions of the code), so
/// a changed text, another engine or the other driver reads as a missing file; the file of the text before is removed.
/// </summary>
public sealed class ShaderCodeCache
{
    readonly CacheStore store;
    readonly string engine;

    public ShaderCodeCache(string dir, string engine, string driver) => (store, this.engine) = (new CacheStore(dir), (engine + " " + driver).Replace('|', ' '));

    /// <summary>The shaders translated because no file was there.</summary>
    public int Compiled { get; private set; }

    /// <summary>The code of <paramref name="text"/>: the install's file, else what <paramref name="compile"/> makes of it (null
    /// when it does not compile: nothing is written then). <paramref name="name"/> names the file and has one current text.
    /// A folder that cannot be written costs the translation, nothing else. One thread at a time.</summary>
    public byte[] Get(string name, string text, Func<string, byte[]> compile)
    {
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)));
        var key = CacheStore.Key(name, hash, engine);
        bool use = CacheStore.Mode != "off";
        if (use && store.Read(name, key) is { } kept && IsCode(kept)) return kept;
        Compiled++;
        var made = compile(text);
        if (made == null || !IsCode(made)) return made;
        if (use)
            try { store.Write(name, key, made, onlyConfig: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return made;
    }

    /// <summary>SPIR-V's magic number and whole words.</summary>
    static bool IsCode(byte[] b) => b.Length >= 20 && b.Length % 4 == 0 && BitConverter.ToUInt32(b, 0) == 0x07230203;
}
