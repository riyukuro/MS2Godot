using System;

namespace Ms2.Ui;

/// <summary>
/// CContentShutdown (commonfiles/contentshutdown.cpp:14-53) held by CContentShutdownManager
/// (client/ms2/contentshutdownmanager.cpp:12-27): server-sent content shutdown flags decoded from
/// CNetworkService::OnGvg kind 7 (networkservice.cpp:817).
/// </summary>
public sealed class ContentShutdownState
{
    /// <summary>CContentShutdown::Content bounds (contentshutdown.h: None = 0, End = 117).</summary>
    public const int None = 0, End = 117;

    readonly bool[] flags = new bool[End];

    /// <summary>CContentShutdown::Decode (@0x1402c4c00, contentshutdown.cpp:26-30): clears all flags and sets each valid content id.</summary>
    public void Apply(ReadOnlySpan<ushort> disabledContents)
    {
        Clear();
        for (int i = 0; i < disabledContents.Length; i++)
        {
            int content = disabledContents[i];
            if (content > None && content < End) flags[content] = true;
        }
    }

    /// <summary>CContentShutdown::Get (@0x1402c4c90, contentshutdown.cpp:33-36): true when <paramref name="content"/> is in (0, 117) and shut down.</summary>
    public bool IsShutdown(int content) => content > None && content < End && flags[content];

    /// <summary>CContentShutdown::Clear (@0x1402c4dc0, contentshutdown.cpp:52).</summary>
    public void Clear() => Array.Clear(flags, 0, flags.Length);
}
