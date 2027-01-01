using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Godot;
using Microsoft.Win32.SafeHandles;
using Ms2.Ui.Launch;
using TreeItem = Ms2.Ui.Launch.TreeItem;

namespace Ms2Godot;

/// <summary>
/// What Android has for files, through the engine's bridge to its Java classes: the app's own folders and the folder the player chose in the
/// system's file chooser. Such a folder has no path; its files are listed and opened by address, and what comes back is a file
/// descriptor that reads as fast as a path does.
/// </summary>
static partial class AndroidFiles
{
    /// <summary>
    /// The one thread that speaks to Java. The engine binds a thread to Java when it first calls it and never unbinds it, and Android ends
    /// the whole app when a bound thread ends: a pool's thread may, this one does not.
    /// </summary>
    static class Java
    {
        static readonly BlockingCollection<Action> work = new();

        static Java() => new System.Threading.Thread(() => { foreach (var act in work.GetConsumingEnumerable()) act(); }) { IsBackground = true, Name = "android files" }.Start();

        public static T Ask<T>(Func<T> what)
        {
            using var ready = new ManualResetEventSlim();
            T got = default;
            Exception why = null;
            work.Add(() =>
            {
                // the quit waits for what runs, and nothing begins after it: the bridge is a part of the engine
                bool open = EngineCalls.Enter();
                try { got = open ? what() : throw new IOException("the app ends"); }
                catch (Exception e) { why = e; }
                finally { if (open) EngineCalls.Leave(); ready.Set(); }
            });
            ready.Wait();
            return why == null ? got : throw new IOException("Android files: " + why.Message, why);
        }

        /// <summary>In turn with the others, but nobody waits for it: the thread may be in the middle of a long list.</summary>
        public static void Tell(Action what) => work.Add(() =>
        {
            if (!EngineCalls.Enter()) return;
            try { what(); }
            catch (Exception e) { EngineCalls.Warn("Android files: " + e.Message); }
            finally { EngineCalls.Leave(); }
        });
    }

    /// <summary>Runs <paramref name="act"/> on the engine's main thread after <paramref name="delay"/>, also while the app is paused: a deferred
    /// call waits for the next frame, and there is none before the app is back.</summary>
    public static void OnMainThreadLater(TimeSpan delay, Action act)
    {
        if (!OperatingSystem.IsAndroid()) return;
        _ = System.Threading.Tasks.Task.Delay(delay).ContinueWith(_ => TellMainThread(act));
    }

    static void TellMainThread(Action act) => Java.Tell(() =>
    {
        using var runtime = Engine.GetSingleton("AndroidRuntime");
        using var activity = runtime.Call("getActivity").AsGodotObject();
        using var godot = activity?.Call("getGodot").AsGodotObject();
        using var run = runtime.Call("createRunnableFromGodotCallable", Callable.From(act)).AsGodotObject();
        godot?.Call("runOnRenderThread", run);
        if (Thrown() is { } why) EngineCalls.Warn("Android: " + why);
    });

    static LowMemory lowMemory;

    /// <summary>Android's word that memory is short (ComponentCallbacks2.onTrimMemory) goes to <see cref="BackgroundMemory.Asked"/>. Once,
    /// at the start.</summary>
    public static void ListenForLowMemory()
    {
        if (!OperatingSystem.IsAndroid() || lowMemory != null) return;
        lowMemory = new LowMemory();
        Java.Tell(() =>
        {
            using var wrapper = Engine.GetSingleton("JavaClassWrapper");
            using var proxy = wrapper.Call("create_proxy", lowMemory, new[] { "android.content.ComponentCallbacks2" }).AsGodotObject();
            using var app = App();
            if (proxy != null) app.Call("registerComponentCallbacks", proxy);
            if (Thrown() is { } why) EngineCalls.Warn("Android: no word when memory is short: " + why);
        });
    }

    /// <summary>The interface's methods, by Java's names. They come on Android's own thread, and the answer runs on the engine's.</summary>
    sealed partial class LowMemory : GodotObject
    {
#pragma warning disable IDE1006
        public void onTrimMemory(int level) => OnMainThreadLater(TimeSpan.Zero, () => BackgroundMemory.Asked(level));
        public void onLowMemory() { }     // the older call: Android sends both
        public void onConfigurationChanged(GodotObject config) { }
#pragma warning restore IDE1006
    }

    static GodotObject App() => Engine.GetSingleton("AndroidRuntime").Call("getApplicationContext").AsGodotObject();
    static GodotObject Class(string name) => Engine.GetSingleton("JavaClassWrapper").Call("wrap", name).AsGodotObject();
    /// <summary>What the last call threw in Java, null for nothing.</summary>
    static string Thrown()
    {
        using var e = Engine.GetSingleton("JavaClassWrapper").Call("get_exception").AsGodotObject();
        return e?.Call("toString").AsString();
    }

    /// <summary>The app's own folders (files): the phone's, then the one on each SD card.</summary>
    public static List<PhoneFiles.Store> Stores() => Java.Ask(() =>
    {
        var list = new List<PhoneFiles.Store>();
        using var app = App();
        // asked for a folder in it, as Settings does: the bridge has no null text
        foreach (var dir in app.Call("getExternalFilesDirs", "Documents").AsGodotArray())
            using (var file = dir.AsGodotObject())
                if (file?.Call("getAbsolutePath").AsString() is { Length: > 0 } path)        // null for a card that is not ready
                    list.Add(new(Path.GetDirectoryName(path), list.Count > 0));
        return list;
    });

    /// <summary>How large the player has Android write, 1 for as usual.</summary>
    public static double TextScale => textScale ??= ReadTextScale();
    static double? textScale;

    /// <summary>The connection in use is one the player pays by its size, as Android sees it: mobile data, or a hotspot marked so. False when it does not say.</summary>
    public static bool Metered()
    {
        if (!OperatingSystem.IsAndroid()) return false;
        try
        {
            return Java.Ask(() =>
            {
                using var app = App();
                using var connections = app.Call("getSystemService", "connectivity").AsGodotObject();
                bool metered = connections.Call("isActiveNetworkMetered").AsBool();
                return Thrown() == null && metered;
            });
        }
        catch (IOException) { return false; }
    }

    static double ReadTextScale()
    {
        try
        {
            return Java.Ask(() =>
            {
                using var app = App();
                using var resolver = app.Call("getContentResolver").AsGodotObject();
                double scale = Class("android.provider.Settings$System").Call("getFloat", resolver, "font_scale", 1f).AsDouble();
                return Thrown() == null && scale > 0 ? scale : 1;
            });
        }
        catch (IOException) { return 1; }
    }

    const string Shared = "com.android.externalstorage.documents";

    /// <summary>Opens the system's file chooser for a folder, at the downloads. The answer is the folder's address, null for none.</summary>
    public static void Pick(Action<string> answer)
    {
        var start = "content://" + Shared + "/document/primary%3ADownload";
        var error = DisplayServer.FileDialogShow("", start, "", false, DisplayServer.FileDialogMode.OpenDir, Array.Empty<string>(),
            Callable.From((bool ok, string[] paths, int _) => answer(ok && paths.Length > 0 ? paths[0] : null)));
        if (error != Error.Ok) { GD.PushWarning("game files: no file chooser: " + error); answer(null); }
    }

    /// <summary>Keeps the right to the chosen folder over the end of the app, and opens it. Null when the app has no right to it.</summary>
    public static IFileTree Open(string address)
    {
        try
        {
            return Java.Ask(() =>
            {
                using var app = App();
                using var resolver = app.Call("getContentResolver").AsGodotObject();
                using var uri = Class("android.net.Uri").Call("parse", address).AsGodotObject();
                const int read = 1, write = 2;
                bool deletes = true;
                resolver.Call("takePersistableUriPermission", uri, read | write);
                if (Thrown() != null)
                {
                    deletes = false;
                    resolver.Call("takePersistableUriPermission", uri, read);
                    if (Thrown() is { } why) { EngineCalls.Warn("game files: the folder may not be read: " + why); return null; }
                }
                return new Tree(address, deletes);
            });
        }
        catch (IOException e) { EngineCalls.Warn("game files: " + e.Message); return null; }
    }

    /// <summary>Gives the right back: the app keeps none it does not need.</summary>
    public static void Forget(string address) => Java.Tell(() =>
    {
        using var app = App();
        using var resolver = app.Call("getContentResolver").AsGodotObject();
        using var uri = Class("android.net.Uri").Call("parse", address).AsGodotObject();
        resolver.Call("releasePersistableUriPermission", uri, 3);
        Thrown();
    });

    /// <summary>Whether the chosen folder is on the disk of an app's folder: "primary:" is the phone's own storage, another name a card's or
    /// a stick's, which stands in the path of the card's folder too.</summary>
    public static bool SameDisk(IFileTree tree, PhoneFiles.Store store)
    {
        if (tree is not Tree t || !t.Root.StartsWith("content://" + Shared + "/", StringComparison.Ordinal)) return false;
        string id = Uri.UnescapeDataString(t.Root[(t.Root.LastIndexOf('/') + 1)..]), disk = id.Split(':')[0];
        return store.Card ? store.Folder.Contains("/" + disk + "/", StringComparison.OrdinalIgnoreCase) : disk == "primary";
    }

    /// <summary>The chosen folder. A file's or folder's id is the one its provider gave.</summary>
    sealed class Tree(string address, bool deletes) : IFileTree
    {
        public string Root => address;

        static readonly string[] Columns = { "document_id", "_display_name", "mime_type", "_size" };
        const string FolderType = "vnd.android.document/directory";

        public IReadOnlyList<TreeItem> List(string folder) => Java.Ask(() =>
        {
            var items = new List<TreeItem>();
            using var app = App();
            using var resolver = app.Call("getContentResolver").AsGodotObject();
            using var documents = Class("android.provider.DocumentsContract");
            using var tree = Class("android.net.Uri").Call("parse", address).AsGodotObject();
            string id = folder == address ? documents.Call("getTreeDocumentId", tree).AsString() : folder;
            using var children = documents.Call("buildChildDocumentsUriUsingTree", tree, id).AsGodotObject();
            using var rows = resolver.Call("query", children, Columns, default(Variant), default(Variant)).AsGodotObject();
            if (Thrown() is { } why) throw new IOException(why);
            if (rows == null) throw new IOException("no answer for the folder");
            try
            {
                while (rows.Call("moveToNext").AsBool())
                {
                    // the quit waits for this: a folder of thousands of photos does not hold it up
                    if (EngineCalls.Closed) throw new IOException("the app ends");
                    string name = rows.Call("getString", 1).AsString();
                    if (string.IsNullOrEmpty(name)) continue;
                    items.Add(new(name, rows.Call("getString", 0).AsString(), rows.Call("getString", 2).AsString() == FolderType, rows.Call("getLong", 3).AsInt64()));
                }
                // a list that broke off (the card was pulled out) is no list
                if (Thrown() is { } broke) throw new IOException(broke);
            }
            finally { rows.Call("close"); }
            return items;
        });

        GodotObject Document(string id)
        {
            using var tree = Class("android.net.Uri").Call("parse", address).AsGodotObject();
            using var documents = Class("android.provider.DocumentsContract");
            return documents.Call("buildDocumentUriUsingTree", tree, id).AsGodotObject();
        }

        public SafeFileHandle Open(string file) => Java.Ask(() =>
        {
            using var app = App();
            using var resolver = app.Call("getContentResolver").AsGodotObject();
            using var uri = Document(file);
            using var opened = resolver.Call("openFileDescriptor", uri, "r").AsGodotObject();
            if (opened == null) throw new IOException(Thrown() ?? "the file does not open");
            return new SafeFileHandle(opened.Call("detachFd").AsInt32(), ownsHandle: true);
        });

        public bool Delete(string file) => deletes && Java.Ask(() =>
        {
            using var app = App();
            using var resolver = app.Call("getContentResolver").AsGodotObject();
            using var uri = Document(file);
            using var documents = Class("android.provider.DocumentsContract");
            bool gone = documents.Call("deleteDocument", resolver, uri).AsBool();
            return Thrown() == null && gone;
        });
    }
}
