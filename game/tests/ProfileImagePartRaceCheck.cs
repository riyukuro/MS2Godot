using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using Godot;
using Ms2.Ui;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/profile_image_part_race.tscn) that two concurrent ProfileImageService.Fetch downloads for
/// the same file name use distinct temporary .part paths and both succeed without clobbering each other's decode or rename.
/// Quits with 0 when all checks pass, else 1.
/// </summary>
public partial class ProfileImagePartRaceCheck : Node
{
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    const string TestName = "part_race_check.png";

    static byte[] TinyPng()
    {
        using var img = Image.CreateEmpty(2, 2, false, Image.Format.Rgba8);
        img.Fill(new Color(0.2f, 0.5f, 0.9f, 1f));
        return img.SavePngToBuffer();
    }

    public override async void _Ready()
    {
        var fails = new List<string>();
        void Check(bool ok, string what) { if (!ok) fails.Add(what); }

        string dir = ProfileImageService.Dir;
        string finalPath = dir + TestName;
        string globalDir = ProjectSettings.GlobalizePath(dir);
        if (Godot.FileAccess.FileExists(finalPath)) DirAccess.RemoveAbsolute(finalPath);

        byte[] png = TinyPng();
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        string host = $"http://127.0.0.1:{port}";
        string url = $"{host}/data/profiles/avatar/1/{TestName}";

        var serve = Task.Run(async () =>
        {
            for (int i = 0; i < 2; i++)
            {
                using var client = await listener.AcceptTcpClientAsync();
                using var stream = client.GetStream();
                var buf = new byte[1024];
                _ = await stream.ReadAsync(buf, 0, buf.Length);
                string header = $"HTTP/1.1 200 OK\r\nContent-Type: image/png\r\nContent-Length: {png.Length}\r\nConnection: close\r\n\r\n";
                byte[] hb = Encoding.ASCII.GetBytes(header);
                await stream.WriteAsync(hb, 0, hb.Length);
                await stream.WriteAsync(png, 0, png.Length);
                await stream.FlushAsync();
            }
        });

        var svc = new ProfileImageService();
        AddChild(svc);
        var cache = new LruCache<string, ImageTexture>(8, StringComparer.OrdinalIgnoreCase, t => t?.Dispose());
        var fetch = typeof(ProfileImageService).GetMethod("Fetch", Private);
        var results = new List<bool>();
        Action<bool> onDone = ok => results.Add(ok);

        fetch.Invoke(svc, new object[] { host, dir, "data/profiles/avatar/1/" + TestName, url, TestName, cache, onDone });
        fetch.Invoke(svc, new object[] { host, dir, "data/profiles/avatar/1/" + TestName, url, TestName, cache, onDone });

        var partPaths = new List<string>();
        for (int i = 0; i < svc.GetChildCount(); i++)
            if (svc.GetChild(i) is HttpRequest req) partPaths.Add(req.DownloadFile);

        Check(partPaths.Count == 2, $"expected 2 HttpRequest children, got {partPaths.Count}");
        Check(partPaths.Distinct(StringComparer.Ordinal).Count() == 2, $"concurrent fetches collided on temp path: [{string.Join(", ", partPaths)}]");
        Check(partPaths.All(p => p.StartsWith(dir, StringComparison.Ordinal) && p.EndsWith(".part", StringComparison.Ordinal)),
            $"unexpected temp paths: [{string.Join(", ", partPaths)}]");

        for (int frame = 0; frame < 300 && results.Count < 2; frame++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        listener.Stop();
        try { await serve.WaitAsync(TimeSpan.FromSeconds(2)); } catch { }

        Check(results.Count == 2 && results.All(r => r), $"expected both fetches to succeed, got [{string.Join(", ", results)}]");
        Check(Godot.FileAccess.FileExists(finalPath), "final cached file missing after download");
        string[] leftovers = Directory.Exists(globalDir) ? Directory.GetFiles(globalDir, TestName + "*.part") : Array.Empty<string>();
        Check(leftovers.Length == 0, $"leftover .part files: [{string.Join(", ", leftovers)}]");

        cache.Remove(TestName);
        if (Godot.FileAccess.FileExists(finalPath)) DirAccess.RemoveAbsolute(finalPath);
        foreach (string f in leftovers) try { File.Delete(f); } catch { }
        RemoveChild(svc);
        svc.Free();

        if (fails.Count == 0)
        {
            GD.Print("ProfileImagePartRaceCheck: PASS");
            GetTree().Quit(0);
        }
        else
        {
            foreach (var f in fails) GD.PrintErr("ProfileImagePartRaceCheck FAIL: " + f);
            GetTree().Quit(1);
        }
    }
}
