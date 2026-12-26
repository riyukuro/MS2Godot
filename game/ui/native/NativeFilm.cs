using Godot;
using Ms2.Swf;
using Ms2.Ui;

namespace Ms2Godot.Ui.Native;

/// <summary>A small picture that stands on its first frame while the clips inside it run: a menu's icon with a gleam over it. The renderer turns
/// the pages (<see cref="Draw"/>), nothing runs on our side.</summary>
/// <remarks><see cref="NativeSweep"/> takes a clip apart into its children; this one keeps each step whole, with every clip inside at its
/// own frame, however deep it lies.</remarks>
public sealed class NativeFilm
{
    /// <summary>What it shows from which step on; one picture that starts at 0 when nothing inside runs.</summary>
    public readonly List<(int From, NativePicture Picture)> Steps = new();
    public int Frames;
    public double Fps;


    /// <summary>One of its pictures has parts that are added to what lies under them: they need a layer that adds.</summary>
    public bool Adds => Steps.Exists(static s => s.Picture.HasAdd);

    /// <summary>Issues every step into <paramref name="layer"/>; with <paramref name="add"/> the parts of that blend mode.</summary>
    public void Draw(DrawLayer layer, bool add = false)
    {
        for (int i = 0; i < Steps.Count; i++)
        {
            if (Steps.Count > 1)
                RenderingServer.CanvasItemAddAnimationSlice(layer.Id, Frames / Fps, Steps[i].From / Fps, (i + 1 < Steps.Count ? Steps[i + 1].From : Frames) / Fps);
            Steps[i].Picture.Draw(layer.Id, Vector2.Zero, Colors.White, add);
        }
    }
}

public sealed partial class NativePictures
{
    readonly Dictionary<string, NativeFilm> films = new();

    /// <summary>The symbol on its first frame, as the clips inside run. It lasts as long as the longest of them.</summary>
    public NativeFilm Film(string symbol)
    {
        if (films.TryGetValue(symbol, out var film))
        {
            if (!preparing)     // with its textures; a picture that needs one to be measured is made here at last
                for (int i = 0; i < film.Steps.Count; i++)
                    film.Steps[i] = (film.Steps[i].From, Get(symbol, 0, Transform2D.Identity, film.Steps[i].From));
            return film;
        }
        film = new NativeFilm { Fps = art.Fps(movie, symbol), Frames = 1 };
        if (Found(symbol) is { } f && f.Scope.Read(f.Id) is { } sym)
        {
            foreach (var k in sym.Children) if (k.First == 0 && SymbolOf(f.Scope, k) is { } c) film.Frames = Math.Max(film.Frames, Longest(c.Scope, c.Symbol));
            for (int i = 0; i < film.Frames; i++)
                if (i == 0 || Array.Exists(sym.Children, k => k.First == 0 && SymbolOf(f.Scope, k) is { } c && Turns(c.Scope, c.Symbol, i)))
                    film.Steps.Add((i, Get(symbol, 0, Transform2D.Identity, i)));
        }
        else Fail("no symbol " + symbol);
        return films[symbol] = film;
    }

    /// <summary>A child's symbol and the scope its own children are read in.</summary>
    (UiScope Scope, LayoutSymbol Symbol)? SymbolOf(UiScope scope, LayoutSymbol.Child k) =>
        k.Id >= 0 ? scope.Read(k.Id) is { } own ? (scope, own) : null
        : FoundClass(k.Class) is { } shared && shared.Scope.Read(shared.Id) is { } s ? (shared.Scope, s) : null;

    int Longest(UiScope scope, LayoutSymbol s)
    {
        int most = s.Frames;
        foreach (var k in s.Children) if (SymbolOf(scope, k) is { } c) most = Math.Max(most, Longest(c.Scope, c.Symbol));
        return most;
    }

    /// <summary>Whether the symbol shows something else at step <paramref name="at"/> than at the one before.</summary>
    bool Turns(UiScope scope, LayoutSymbol s, int at)
    {
        int frame = at % s.Frames;
        foreach (var k in s.Children)
        {
            if (s.Frames > 1 && (k.First == frame || k.Last == frame - 1 || frame == 0 || Array.Exists(k.Moves, m => m.Frame == frame))) return true;
            if (k.First <= frame && k.Last >= frame && SymbolOf(scope, k) is { } c && Turns(c.Scope, c.Symbol, at)) return true;
        }
        return false;
    }
}
