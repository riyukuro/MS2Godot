using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Ms2.Ui.Tests;

/// <summary>Serves a pack's folder; <see cref="Answer"/> may write something else to the line and say so.</summary>
internal sealed class PackFileServer : IDisposable
{
    readonly TcpListener listener = new(IPAddress.Loopback, 0);
    readonly CancellationTokenSource end = new();
    public readonly ConcurrentQueue<string> Asked = new();
    public readonly ConcurrentQueue<string> Heads = new();
    public Func<string, NetworkStream, Task<bool>> Answer = (_, _) => Task.FromResult(false);
    readonly string folder;

    public PackFileServer(string folder)
    {
        this.folder = folder;
        listener.Start();
        _ = Task.Run(async () =>
        {
            try { while (true) _ = Serve(await listener.AcceptTcpClientAsync(end.Token)); }
            catch (Exception) { }
        });
    }

    public string Url => $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/pack";

    async Task Serve(TcpClient client)
    {
        using var _ = client;
        try
        {
            var s = client.GetStream();
            using var read = new StreamReader(s, Encoding.ASCII, false, 1024, true);
            while (await read.ReadLineAsync(end.Token) is { Length: > 0 } line)
            {
                string path = line.Split(' ')[1], head = line;
                while (await read.ReadLineAsync(end.Token) is { Length: > 0 } more) head += "\n" + more;
                Heads.Enqueue(head);
                path = path["/pack/".Length..];
                Asked.Enqueue(path);
                if (await Answer(path, s)) return;
                string file = Path.Combine(folder, path);
                if (File.Exists(file)) await Send(s, File.ReadAllBytes(file));
                else await s.WriteAsync("HTTP/1.1 404 No\r\nContent-Length: 0\r\n\r\n"u8.ToArray());
            }
        }
        catch (Exception) { }     // the client has closed the line
    }

    public static async Task Send(NetworkStream s, byte[] body, int? told = null)
    {
        await s.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {told ?? body.Length}\r\n\r\n"));
        await s.WriteAsync(body);
    }

    public void Dispose() { end.Cancel(); listener.Stop(); }
}
