using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Ui;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>
/// What the behaviour check has to know of one window. A new window needs: how it is filled and opened (the same for the original's
/// movie and the native window), where its parts are, the steps that are always played, and what a random walk may do.
/// </summary>
public abstract class BehaviourWindow
{
    protected const BindingFlags Private = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    public HudScene Hud;
    public WindowBehaviourDriver Driver;

    protected T Field<T>(string name) where T : class => typeof(HudScene).GetField(name, Private)!.GetValue(Hud) as T;
    protected void Set(string name, object value) => typeof(HudScene).GetField(name, Private)!.SetValue(Hud, value);
    protected object Call(string name, params object[] args) => typeof(HudScene).GetMethod(name, Private)!.Invoke(Hud, args);

    /// <summary>Done once before the first open.</summary>
    public abstract Task Prepare();
    /// <summary>The window's data as new: every play starts with the same.</summary>
    public abstract void Fresh();
    public abstract void Open();
    public abstract void CloseAtOnce();
    /// <summary>After <see cref="Fresh"/>, before what is recorded: what a movie needs that was loaded just now.</summary>
    public virtual Task Settle() => Task.CompletedTask;
    /// <summary>The open window, null when it is closed.</summary>
    public abstract MovieDialog Dialog { get; }
    /// <summary>The objects whose calls are written down: the controller, what sends its packets.</summary>
    public abstract IEnumerable<object> Askers { get; }
    /// <summary>The calls that are carried out as well as written down.</summary>
    public virtual ICollection<string> Done => Array.Empty<string>();
    /// <summary>Delegates that are no request (logs, the port's own bookkeeping).</summary>
    public virtual ICollection<string> Ignored => Array.Empty<string>();

    /// <summary>Where the movie's own point lies in the native window, which begins further out when something stands out of it.</summary>
    public virtual Vector2 Corner => Vector2.Zero;
    /// <summary>What is open is the native window, not the movie.</summary>
    public virtual bool Drawn => Dialog.View.Native != null;
    /// <summary>The tooltips of what the mouse only passes are compared too, not just the one of the part it stops over: which of those come up
    /// is a matter of a picture more or less.</summary>
    public virtual bool TipsOnTheWay => true;
    /// <summary>How long the picture moves is compared.</summary>
    public virtual bool Timed => true;
    /// <summary>What is compared, in the window's units.</summary>
    public abstract Rect2 Area { get; }
    /// <summary>The first part that holds a point names it.</summary>
    public abstract IEnumerable<WindowPart> Parts { get; }

    /// <summary>The canvas of the native window, null while the movie is shown.</summary>
    protected T Canvas<T>() where T : Node => Dialog is { } d ? Under<T>(d) : null;

    static T Under<T>(Node n) where T : Node
    {
        foreach (var child in n.GetChildren()) if ((child as T ?? Under<T>(child)) is { } found) return found;
        return null;
    }
    /// <summary>The place of a part by its name, in the window's units: where a person would put the mouse.</summary>
    public abstract Vector2 Place(string kind, int index);
    /// <summary>A place depends on what the window shows at that step: it is asked of the native window, and the movie is played with
    /// the same places.</summary>
    public virtual bool PlacesMove => false;
    /// <summary>The movie covers the whole stage where the native window has a place on it: the window's units begin at that place there too.</summary>
    public virtual bool MovieCovers => false;
    /// <summary>It opens in the middle by what it shows. The movie counts parts it hides and opens beside it: it is put where the native window stands.</summary>
    public virtual bool OwnMiddle => false;
    /// <summary>The same part in the movie, where its layout is another one: <paramref name="at"/> is the native window's place.</summary>
    public virtual Vector2 InMovie(string text, Vector2 at) => at;
    /// <summary>What a worker still brings is there.</summary>
    public virtual bool Ready => true;
    /// <summary>What the window's state is beside its picture, as the controller knows it.</summary>
    public virtual IEnumerable<(string Name, string Value)> State() { yield break; }
    /// <summary>An answer of the server that comes while the window is open.</summary>
    public virtual void Server(string what) => throw new ArgumentException("no server answer " + what);

    /// <summary>The steps that are always played, one list for each open.</summary>
    public abstract string[] Script { get; }
    /// <summary>The next step of a random walk, or a few that belong together, "a; b".</summary>
    public abstract string Wander(Random random);

    protected static string Pick(Random r, params string[] of) => of[r.Next(of.Length)];

    /// <summary>A place in a step: "tab 3", "search", or "@120,40" in the window's units.</summary>
    public Vector2 Place(string text)
    {
        text = text.Trim();
        if (text.StartsWith('@') && text[1..].Split(',') is [var x, var y])
            return new Vector2(float.Parse(x, CultureInfo.InvariantCulture), float.Parse(y, CultureInfo.InvariantCulture));
        int space = text.LastIndexOf(' ');
        return space > 0 && int.TryParse(text[(space + 1)..], out int index) ? Place(text[..space], index) : Place(text, -1);
    }
}
