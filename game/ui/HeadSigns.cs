using System;
using System.Collections.Generic;
using Godot;

namespace Ms2Godot.Ui;

/// <summary>
/// The signs of one kind that one layer shows over the heads. The engine draws them, one canvas item each, or, with the option
/// "Original windows" and when the packs lack a part, the movie's own clips stand there. What a sign shows is kept apart from its
/// drawing, so the option takes effect on the signs that stand already.
/// </summary>
public abstract class HeadSigns
{
    protected readonly Node Layer;
    /// <summary>Both ways draw in here, so the place among the layer's other parts stays.</summary>
    protected internal readonly Node2D Host;
    bool opened;
    int made;

    static readonly HashSet<HeadSigns> live = new();

    protected HeadSigns(Node layer)
    {
        Layer = layer;
        Host = new Node2D { Name = "signs" };
        layer.AddChild(Host);
    }

    // at the end of the constructor of each kind: the layer may stand in the tree already
    protected void Begin()
    {
        Layer.TreeEntered += Entered;
        Layer.TreeExiting += Exiting;
        if (Layer.IsInsideTree()) Entered();
    }

    /// <summary>Whether the engine draws the signs now.</summary>
    protected bool Native { get; private set; }
    /// <summary>Whether the engine's way is open, also of a layer that is not in the tree yet.</summary>
    protected bool Opened => Native && opened;
    protected bool Showing => Opened && GodotObject.IsInstanceValid(Layer) && Layer.IsInsideTree();
    /// <summary>The drawing order of the next sign: later ones stand over earlier ones.</summary>
    protected int NextIndex() => made++;

    protected static bool Wanted => !Settings.OriginalInventory;

    protected abstract int Count { get; }
    /// <summary>Whether the packs hold what the engine's way draws from.</summary>
    protected abstract bool Usable { get; }
    protected abstract void OpenArt();
    protected abstract void CloseArt();
    /// <summary>Gives every sign that has none a drawing in the way <see cref="Native"/> names.</summary>
    protected abstract void RaiseAll();
    protected abstract void DropAll();
    /// <summary>After the way was chosen, and when the layer enters (true) or leaves the tree.</summary>
    protected virtual void Hold(bool inTree) { }

    /// <summary>Decides the way: with the first sign, and again when the option changes.</summary>
    protected void Choose()
    {
        Native = Wanted && Usable;
        if (Native) Open();
    }

    void Open()
    {
        if (opened) return;
        opened = true;
        OpenArt();
    }

    void Close()
    {
        if (!opened) return;
        opened = false;
        CloseArt();
    }

    /// <summary>Every layer's signs in the way the option names now.</summary>
    public static void ShowAsChosen()
    {
        foreach (var l in live) l.Switch();
    }

    void Switch()
    {
        bool was = Native;
        if (Count == 0) { Close(); Native = false; Hold(true); return; }
        Choose();
        if (Native == was) return;
        DropAll();
        RaiseAll();
        if (!Native) Close();
        Hold(true);
    }

    void Entered()
    {
        live.Add(this);
        Hold(true);
        if (!Native || opened) return;
        Open();
        RaiseAll();
    }

    void Exiting()
    {
        live.Remove(this);
        Hold(false);
        LetGo();
    }

    /// <summary>What the engine draws is given back. Once: a layer that is freed hears of its end before it leaves the tree.</summary>
    protected void LetGo()
    {
        if (!opened) return;
        DropAll();
        Close();
    }
}
