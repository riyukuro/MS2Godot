using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Ms2.Ui.Accessibility;

/// <summary>
/// The voices of an engine that must not be asked while the system's speech service is away: Godot on Linux connects to it once,
/// on its first text-to-speech call, and from then on logs an error at every call if that failed (tts_linux.cpp,
/// "Parameter "synth" is null"), also when the service has come up since. So the service is looked for first, off this
/// thread and at most every <see cref="RetryMs"/>, only while someone asks for voices; once it answered the engine connects,
/// and <see cref="ConnectMs"/> later it is asked for its voices, one time. Until then there is no voice.
/// </summary>
public sealed class ServiceVoices
{
    /// <summary>The time between two looks for a service that did not answer.</summary>
    public const ulong RetryMs = 5000;
    /// <summary>The time the engine's connection thread has to start; asked after that, the engine waits for the connection itself.</summary>
    public const ulong ConnectMs = 500;

    readonly Func<Task<bool>> look;
    readonly Action connect;
    readonly Func<IReadOnlyList<TtsVoice>> ask;
    readonly Func<ulong> now;

    Task<bool> looking;
    ulong lookAgainAt, askAt;
    bool connected;
    IReadOnlyList<TtsVoice> voices;

    /// <param name="look">Looks for the service, without blocking the caller.</param>
    /// <param name="connect">Makes the engine connect to it (called once).</param>
    /// <param name="ask">Reads the engine's voices (called once).</param>
    /// <param name="now">Milliseconds.</param>
    public ServiceVoices(Func<Task<bool>> look, Action connect, Func<IReadOnlyList<TtsVoice>> ask, Func<ulong> now)
    {
        this.look = look;
        this.connect = connect;
        this.ask = ask;
        this.now = now;
    }

    public IReadOnlyList<TtsVoice> Voices
    {
        get
        {
            if (voices != null) return voices;
            ulong t = now();
            if (!connected)
            {
                if (looking == null)
                {
                    if (t < lookAgainAt) return Array.Empty<TtsVoice>();
                    looking = look();
                }
                if (!looking.IsCompleted) return Array.Empty<TtsVoice>();
                bool there = looking.IsCompletedSuccessfully && looking.Result;
                looking = null;
                if (!there) { lookAgainAt = t + RetryMs; return Array.Empty<TtsVoice>(); }
                connected = true;
                connect();
                askAt = t + ConnectMs;
            }
            if (t < askAt) return Array.Empty<TtsVoice>();
            return voices = ask() ?? Array.Empty<TtsVoice>();
        }
    }
}
