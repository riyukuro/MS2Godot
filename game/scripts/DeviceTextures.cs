using System;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Cache;
using Ms2.Formats.Pack;
using Ms2.Formats.Pixels;
using LoadTrace = Ms2.Formats.Cache.LoadTrace;

namespace Ms2Godot;

/// <summary>
/// The client's block-compressed textures (BC1, BC2, BC3) on a device that has no BC formats, as nearly every phone's: each is
/// made ETC2 of the same size in memory (DXT1 as RGB, DXT3 and DXT5 as RGBA) the first time it is read and kept per install
/// (<see cref="TextureStore"/>, user://textures). Without it the engine uploads such a texture as RGBA8, 4 to 8 times the memory.
/// A texture of up to 64x64 stays that way (a file each costs more than the memory). A device with BC, every desktop, asks once and does nothing else.
/// </summary>
public static class DeviceTextures
{
    const string Root = "user://textures";

    /// <summary>The folder's size limit: a map's textures are 100 to 300 MB, so several maps' worth.</summary>
    const long Limit = 1L << 30;

    /// <summary>The largest texture, in pixels, left to the engine's RGBA8.</summary>
    const int SmallPixels = 64 * 64;

    /// <summary>The most bytes that wait to be written; past it a texture is not kept, and its next load converts it again.</summary>
    const long MaxPending = 64L << 20;

    static readonly Lazy<bool> convert = new(() =>
    {
        bool needed = Needed();
        if (needed) folder = ProjectSettings.GlobalizePath(Root);   // asked with it: the store is opened on any thread
        return needed;
    });
    static string folder;
    static readonly Lazy<TextureStore> store = new(Open);
    static Lazy<TextureLinks> links = new(() => new TextureLinks(folder));
    static long pending;

    /// <summary>What the conversion did in this run, for the load's log line and the tests.</summary>
    public static int Converted, FromStore;
    /// <summary>Those of <see cref="FromStore"/> found by their archive entry, the original not read (<see cref="Find"/>).</summary>
    public static int Linked;
    /// <summary>The time of the conversions and of the reads, in Stopwatch ticks.</summary>
    public static long ConvertTicks, ReadTicks;

    static (int Converted, int FromStore, int Linked, long ConvertTicks, long ReadTicks) loadFrom;

    /// <summary>A field load begins: <see cref="LoadEnds"/> counts from here.</summary>
    public static void LoadBegins()
    {
        _ = Converts;   // asked here, on the main thread: Find asks the engine nothing
        loadFrom = (Converted, FromStore, Linked, Interlocked.Read(ref ConvertTicks), Interlocked.Read(ref ReadTicks));
    }

    /// <summary>One log line for a field load on a device that converts: how many textures, and the time of all threads for it.</summary>
    public static void LoadEnds(string field)
    {
        if (!Converts) return;
        static double Ms(long ticks) => ticks * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        GD.Print($"textures: converted {Converted - loadFrom.Converted} in {Ms(Interlocked.Read(ref ConvertTicks) - loadFrom.ConvertTicks):0} ms, "
            + $"{FromStore - loadFrom.FromStore} kept ones ({Linked - loadFrom.Linked} without their originals) read in {Ms(Interlocked.Read(ref ReadTicks) - loadFrom.ReadTicks):0} ms, for {field}");
    }

    /// <summary>Whether this device needs the conversion.</summary>
    public static bool Converts => convert.Value;

    static bool Needed()
    {
        if (TestHooks.Env(Hook.NO_BC) == "1") return true;
        // null without a RenderingDevice (headless): nothing is uploaded
        if (RenderingServer.GetRenderingDevice() is not { } rd) return false;
        const RenderingDevice.TextureUsageBits use = RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.CanUpdateBit;
        bool Has(RenderingDevice.DataFormat f) => rd.TextureIsFormatSupportedForUsage(f, use);
        bool bc = Has(RenderingDevice.DataFormat.Bc1RgbUnormBlock) && Has(RenderingDevice.DataFormat.Bc2UnormBlock) && Has(RenderingDevice.DataFormat.Bc3UnormBlock);
        if (bc) return false;
        bool etc2 = Has(RenderingDevice.DataFormat.Etc2R8G8B8UnormBlock) && Has(RenderingDevice.DataFormat.Etc2R8G8B8A8UnormBlock);
        EngineCalls.Print(etc2 ? "textures: no BC formats on this device, converted to ETC2" : "textures: neither BC nor ETC2 formats on this device, uploaded as RGBA8");
        return etc2;
    }

    static TextureStore Open()
    {
        var s = new TextureStore(folder, Limit);
        Task.Run(() =>
        {
            try { s.Trim(); }
            catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { EngineCalls.Warn("texture store: " + e.Message); }
        });
        return s;
    }

    /// <summary>The archive entry a texture file was read from, as it was before the read, and whether its largest level was to be
    /// dropped: what <see cref="Fit"/> links the kept texture to.</summary>
    public readonly struct Origin(PackSet.EntryStamp stamp, bool halved)
    {
        public readonly PackSet.EntryStamp Stamp = stamp;
        public readonly bool Halved = halved, Known = true;
    }

    /// <summary>
    /// The kept texture of an archive entry, found without reading the entry (<see cref="TextureLinks"/>), to be made an image by
    /// <see cref="Make"/> and disposed; null when the entry must be read, and then <paramref name="origin"/> goes with its bytes to
    /// <see cref="PackedBytes.LoadTexture"/>. No engine call: a worker asks before it takes the gate. Always null on a device
    /// that shows the originals, and until the device was asked (<see cref="Converts"/>).
    /// </summary>
    public static TextureStore.Loan? Find(PackSet packs, string archive, string entry, bool halved, out Origin origin)
    {
        origin = default;
        if (!convert.IsValueCreated || !convert.Value) return null;
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        using var step = LoadTrace.In("kept texture", LoadTrace.On ? archive + "|" + entry : null);
        if (packs.StampOf(archive, entry) is not { } stamp) return null;
        origin = new Origin(stamp, halved);
        if (links.Value.Find(stamp, halved) is not { } link || store.Value.Rent(link.Key) is not { } kept) return null;
        if (link.Dropped > 0) TextureDetail.Count(link.Dropped);
        Interlocked.Increment(ref FromStore);
        Interlocked.Increment(ref Linked);
        Interlocked.Add(ref ReadTicks, System.Diagnostics.Stopwatch.GetTimestamp() - t0);
        return kept;
    }

    /// <summary>The image of a kept texture (under <see cref="EngineCalls.Gate"/> when not on the main thread).</summary>
    public static Image Make(in TextureStore.Loan kept)
    {
        var image = new Image();
        Set(image, kept.Width, kept.Height, kept.Mipmaps, kept.Layout, kept.Bytes);
        return image;
    }

    /// <summary>
    /// Makes <paramref name="image"/>, just loaded from the DDS file <paramref name="file"/>, one this device can show; nothing on a
    /// device that shows it as it is. Under <see cref="EngineCalls.Gate"/> when not on the main thread, as every engine call.
    /// <paramref name="origin"/>: the archive entry of the file, when <see cref="Find"/> gave one; <paramref name="dropped"/>: the
    /// bytes the file lost with its largest level.
    /// </summary>
    public static void Fit(Image image, ReadOnlySpan<byte> file, in Origin origin = default, int dropped = 0)
    {
        if (!convert.Value || !DdsPixels.IsBlockCompressed(file)) return;
        int w = image.GetWidth(), h = image.GetHeight();
        if ((long)w * h <= SmallPixels) return;
        TextureStore.Layout layout;
        Etc2FromBc.Source from;
        switch (image.GetFormat())
        {
            // the engine samples a DXT1 texture's alpha as 1 on every device, so its one-bit alpha has nothing to keep
            case Image.Format.Dxt1: (layout, from) = (TextureStore.Layout.Etc2Rgb8, Etc2FromBc.Source.Bc1); break;
            case Image.Format.Dxt3: (layout, from) = (TextureStore.Layout.Etc2Rgba8, Etc2FromBc.Source.Bc2); break;
            case Image.Format.Dxt5: (layout, from) = (TextureStore.Layout.Etc2Rgba8, Etc2FromBc.Source.Bc3); break;
            default: return;
        }
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        string key;
        using (LoadTrace.In("texture key", null, file.Length)) key = TextureStore.KeyOf(file);
        using var step = LoadTrace.In("device texture", null, file.Length);
        if (store.Value.Rent(key) is { } kept)
            using (kept)
                if (kept.Width == w && kept.Height == h && kept.Mipmaps == image.HasMipmaps() && kept.Layout == layout)
                {
                    Set(image, w, h, kept.Mipmaps, layout, kept.Bytes);
                    Interlocked.Increment(ref FromStore);
                    Interlocked.Add(ref ReadTicks, System.Diagnostics.Stopwatch.GetTimestamp() - t0);
                    if (origin.Known && links.Value.Add(origin.Stamp, origin.Halved, TextureLinks.Link.Of(key, dropped))) Task.Run(WriteLinks);
                    return;
                }
        byte[] bytes;
        using (LoadTrace.In("convert", null, file.Length)) bytes = Etc2FromBc.Convert(image.GetData(), from);
        Interlocked.Increment(ref Converted);
        var made = new TextureStore.Texture(w, h, image.HasMipmaps(), layout, bytes);
        Set(image, w, h, made.Mipmaps, layout, bytes);
        Interlocked.Add(ref ConvertTicks, System.Diagnostics.Stopwatch.GetTimestamp() - t0);
        Keep(key, made, origin, dropped);
    }

    static void WriteLinks()
    {
        try { links.Value.Write(); }
        catch (Exception e) { EngineCalls.WarnOnce("texture links", "texture store: its table is not written, " + e.Message); }   // nobody waits for this task
    }

    static void Set(Image image, int w, int h, bool mipmaps, TextureStore.Layout layout, ReadOnlySpan<byte> bytes)
    {
        using var v = PackedBytes.Of(bytes);
        image.Call(Image.MethodName.SetData, w, h, mipmaps, (int)FormatOf(layout), v);
    }

    static Image.Format FormatOf(TextureStore.Layout l) => l == TextureStore.Layout.Etc2Rgb8 ? Image.Format.Etc2Rgb8 : Image.Format.Etc2Rgba8;

    static void Keep(string key, TextureStore.Texture t, Origin origin, int dropped)
    {
        if (Interlocked.Add(ref pending, t.Bytes.Length) > MaxPending) { Interlocked.Add(ref pending, -t.Bytes.Length); return; }
        Task.Run(() =>
        {
            try
            {
                store.Value.Write(key, t);
                // after the picture, never before it: a link always leads to a whole file
                if (origin.Known && links.Value.Add(origin.Stamp, origin.Halved, TextureLinks.Link.Of(key, dropped))) WriteLinks();
            }
            catch (Exception e) { EngineCalls.WarnOnce("texture store", "texture store: a texture is not kept, " + e.Message); }   // nobody waits for this task: any error ends here
            finally { Interlocked.Add(ref pending, -t.Bytes.Length); }
        });
    }

    /// <summary>The table as the next start finds it (tests).</summary>
    internal static void ReadLinksAnew() => links = new(() => new TextureLinks(folder));

    /// <summary>The bytes that still wait to be written (tests).</summary>
    internal static long Pending => Interlocked.Read(ref pending);
}
