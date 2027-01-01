using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The pictures nobody can name before a sign asks for them: the symbols and backgrounds players wear. When a crowd came into view the
/// frame that drew it first flattened every one of them, all frames of each, and read their atlases. They are made on a worker
/// instead, their atlases read by the shared readers, and the sign draws them a few frames after its name.
/// </summary>
public sealed partial class NativePictures
{
    const int MaxLater = 256;
    const double FrameMs = 3;
    static ulong frame;
    static double spent;

    sealed class LaterPictures
    {
        public NativePicture[] Pictures = [];
        /// <summary>Being made or read; made (perhaps to nothing).</summary>
        public bool Busy, Made;
    }

    readonly Dictionary<(string Name, Transform2D Place, float Size), LaterPictures> later = new();
    NativePictures maker;           // the worker's own: one thread at a time
    Task made = Task.CompletedTask;

    IEnumerable<NativePicture> MadeLater() => later.Values.SelectMany(l => l.Pictures);

    /// <summary>Pictures asked for with <see cref="Later"/> are ready to be drawn. On the main thread.</summary>
    internal event Action Came;

    /// <summary>
    /// The pictures <paramref name="make"/> gives, which runs on a worker the first time. False while they are not there yet:
    /// <see cref="Came"/> tells when to ask again. None when the movies lack them. The other arguments are what they are known by.
    /// </summary>
    internal bool Later(string name, Transform2D place, float size, Func<NativePictures, NativePicture[]> make, out NativePicture[] pictures)
    {
        pictures = [];
        var key = (name, place, size);
        if (!later.TryGetValue(key, out var l))
        {
            if (later.Count >= MaxLater)
                foreach (var old in later.Where(p => !p.Value.Busy).ToList())
                {
                    foreach (var p in old.Value.Pictures) p.Shapes?.LetGo();
                    later.Remove(old.Key);
                }
            later[key] = l = new LaterPictures();
        }
        if (l.Busy) return false;
        if (!l.Made || Lacks(l) || l.Pictures.Any(static p => p.LacksShapes))
        {
            Bring(l, name, make);
            return false;
        }
        foreach (var p in l.Pictures)
        {
            Textured(p);
            if (p.Left.Count > 0) Fail(name + ": " + p.Left[0]);
        }
        pictures = l.Pictures;
        return true;
    }

    /// <summary>The same for a picture of these that is flattened already: its atlases are read and the meshes of its outlines made,
    /// so that the frame that draws it first does neither.</summary>
    internal bool Later(string name, Func<NativePictures, NativePicture> known)
    {
        if (!later.TryGetValue((name, Transform2D.Identity, 0), out var l) || l.Pictures is not [var picture])
        {
            preparing = true;       // naming it would take its atlases here
            try { picture = known(this); }
            finally { preparing = false; }
        }
        return Later(name, Transform2D.Identity, 0, _ => [picture], out _);
    }

    // whether an atlas would have to be loaded for them
    bool Lacks(LaterPictures l)
    {
        foreach (var p in l.Pictures)
            if (!p.Ready)
                foreach (var f in p.FilesToTake()) if (!pages.ContainsKey(f)) return true;
        return false;
    }

    // goes on in the main thread's next frame after each wait
    async void Bring(LaterPictures l, string name, Func<NativePictures, NativePicture[]> make)
    {
        l.Busy = true;
        var reads = new List<UiAssets.AtlasReads>();
        var held = new List<Texture2D>();       // atlases there already: not to go before the sign draws from them
        Task<(NativePicture[] Pictures, List<(string, int, string, string)> Named)> work = null;
        Task<ClipShapes[]> shaping;
        // the meshes right behind, not after the main thread has seen the pictures: that would show them a frame later
        if (l.Made) shaping = Shaping(l.Pictures);
        else
        {
            made = work = made.ContinueWith(_ => (maker ??= new NativePictures(new NativeArt(art.Assets), movie)).Alone(name, make), TaskScheduler.Default);
            shaping = work.ContinueWith(static t => t.IsCompletedSuccessfully && !t.Result.Pictures.Any(static p => p.NeedsTexture) ? ShapesOf(t.Result.Pictures) : [], TaskScheduler.Default);
        }
        ClipShapes[] shapes = [];
        await Task.Yield();         // never back into the caller, who is drawing, however fast the rest is
        try
        {
            if (work != null)
            {
                var (got, asked) = await work;
                named.UnionWith(asked);
                if (got.Any(static p => p.NeedsTexture)) shaping = Shaping(got = make(this));      // a whole image: only its texture tells the size
                foreach (var p in got) p.OnSheet = onSheet;
                (l.Pictures, l.Made) = (got, true);
            }
            await Read();
        }
        catch (Exception e)
        {
            Lost(e);
        }
        try
        {
            shapes = await shaping;
            await Turn();
            // an atlas read for a window was let go with the window's others before this could take it: read once more, for this
            if (Came != null && Files().Any(f => !art.Assets.AtlasThere(f, out _) && !art.Assets.AtlasNamed(f)))
            {
                await Read();
                await Turn();
            }
            long from = System.Diagnostics.Stopwatch.GetTimestamp();
            // whoever asked may be gone: then nothing is taken
            Ahead.UnionWith(Files());       // another sign's draw may have cleared it since
            if (Came != null) foreach (var p in l.Pictures) { Textured(p); p.ToSheet(); }
            foreach (var s in shapes)
            {
                s.Ready();
                if (Came == null) s.LetGo();
            }
            spent += System.Diagnostics.Stopwatch.GetElapsedTime(from).TotalMilliseconds;
        }
        catch (Exception e)
        {
            Lost(e);
        }
        // whatever failed: who asked is told, or it would wait for ever
        l.Busy = false;
        try { Came?.Invoke(); }
        finally { foreach (var r in reads) UiAssets.DropAtlasReads(r); }
        GC.KeepAlive(held);

        // shown without it from now on, not tried again
        void Lost(Exception e)
        {
            foreach (var s in shapes) s.LetGo();
            (l.Pictures, l.Made) = ([], true);
            GD.PushWarning($"{movie}: {name} is not shown: {e.Message}");
        }

        List<string> Files() => l.Pictures.Where(static p => !p.Ready).SelectMany(static p => p.FilesToTake()).Distinct().ToList();

        // many may be read in the same moment: a frame makes the textures of a few
        async Task Turn()
        {
            while (frame == Engine.GetProcessFrames() && spent >= FrameMs) await Task.Delay(4);
            if (frame != Engine.GetProcessFrames()) (frame, spent) = (Engine.GetProcessFrames(), 0);
        }

        async Task Read()
        {
            var files = Files();
            Ahead.UnionWith(files);
            while (files.Count > 0)
            {
                files.RemoveAll(f =>
                {
                    if (!art.Assets.AtlasThere(f, out var there)) return false;
                    if (there != null) held.Add(there);
                    return true;
                });
                if (art.Assets.ReadAtlases(files, movie) is { } r)
                {
                    reads.Add(r);
                    files.RemoveAll(r.Holds);
                    await Task.Run(() => UiAssets.WaitRead(r));
                }
                // read for others, who may let it go again; one that is not on its way is missing, or never read ahead
                files.RemoveAll(f => !art.Assets.AtlasOnItsWay(f));
                if (files.Count > 0) await Task.Delay(5);
            }
        }
    }

    static Task<ClipShapes[]> Shaping(NativePicture[] pictures) => Task.Run(() => ShapesOf(pictures));
    static ClipShapes[] ShapesOf(NativePicture[] pictures) => pictures.Where(static p => p.LacksShapes).Select(ClipShapes.Of).ToArray();

    // pictures only the caller knows: the main thread gives them textures while this goes on with the next
    (NativePicture[], List<(string, int, string, string)>) Alone(string name, Func<NativePictures, NativePicture[]> make)
    {
        long bytes = GC.GetAllocatedBytesForCurrentThread(), from = System.Diagnostics.Stopwatch.GetTimestamp();
        preparing = true;
        cache.Clear();
        stretched.Clear();
        stretchedCount = 0;
        named.Clear();
        var got = make(this);
        NativeWindowArt.CountWork(movie + " " + name, got.Length, bytes, from);
        return (got, [.. named]);
    }
}
