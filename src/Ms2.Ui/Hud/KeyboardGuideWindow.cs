namespace Ms2.Ui.Hud;

public enum KeyboardGuidePart { None, Body, Bar, Close }

/// <summary>
/// The key guide without its movie: the sheet of the device, a bar to drag it by and the close button
/// (UIKeyboardGuideDialog; the client only names the device, uikeyboardguidedialog.cpp:34).
/// </summary>
public sealed class KeyboardGuideWindow : PlacedWindow
{
    public static readonly ChatRect Close = new(1173, 8, 26, 27);

    static readonly PressSounds sounds = PressSounds.Of((KeyboardGuidePart.None, "nothing"), (KeyboardGuidePart.Body, "the sheet"), (KeyboardGuidePart.Bar, "the title bar"));

    public KeyboardGuideModel Model { get; }

    public KeyboardGuideWindow(KeyboardGuideModel model)
    {
        Model = model;
        model.Changed = () => Relay();
    }

    public override double Width => KeySheet.Width;
    public override double Height => KeySheet.HeightOf(Model.Sheet);
    /// <summary>The bar the movie lies over the sheet's top.</summary>
    public override double BarHeight => 40;
    public override PressSounds Sounds => sounds;

    protected override void Lay(PlaceList into) => into.Add((int)KeyboardGuidePart.Close, 0, Close.X, Close.Y, Close.W, Close.H);

    /// <summary>The close button is answered by the base.</summary>
    protected override void Click(PlaceHit hit, bool shift) { }

    public override (int Part, int Index) PadFirst => ((int)KeyboardGuidePart.Close, 0);
    public override string PadWord(PlaceHit hit) => "close";
}
