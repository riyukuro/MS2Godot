using Ms2.Ui.Hud;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>The own pets' window and the one of another player's pet as the engine draws them: one drawing for both, since the
/// second is the first page of the first.</summary>
public partial class HudScene
{
    ProgressLook petSystemLook, otherPetLook;
    /// <summary>A window is being given its other form: its controller stays, so what follows its close does not happen.</summary>
    bool formChanges;

    ProgressLook PetSystemLook() => petSystemLook ??= new(PetSystemCanvas.Movie, PetSystemCanvas.Ask)
    {
        Shown = () => PetSystemOpen ? petSystemMovie : null, IsNative = () => petSystem?.Native != null,
        Again = () => { petSystem.Keep(); petSystemMovie = OtherForm(petSystemMovie, NewPetSystemView); },
    };

    ProgressLook OtherPetLook() => otherPetLook ??= new(PetSystemCanvas.Movie, PetSystemCanvas.Ask)
    {
        PicturesOf = PetSystemLook(),
        Shown = () => OtherPetOpen ? otherPetMovie : null, IsNative = () => otherPet?.Native != null,
        Again = () => { otherPet.Keep(); otherPetMovie = OtherForm(otherPetMovie, NewOtherPetView); },
    };

    MovieDialog OtherForm(MovieDialog now, Func<MovieDialog> make)
    {
        formChanges = true;
        try { return now.ReplacedBy(make); }
        finally { formChanges = false; }
    }

    MovieDialog NewPetSystemView() => NewPetView(PetSystemLook(), petSystem, petSystemPicture);
    MovieDialog NewOtherPetView() => NewPetView(OtherPetLook(), otherPet, otherPetPicture);

    MovieDialog NewPetView(ProgressLook look, PetSystemDialogController c, PetPicture picture)
    {
        c.Native = null;
        _ = ProgressLooks;
        MovieDialog made = null;
        return made = picture.Bind(NewProgressView(look, c, PhonePetWindow.LayoutWidth,
            () =>
            {
                var h = new PetSystemWindowHost(c);
                string pet = null;
                return (h, (art, image, missing) => new PetSystemCanvas(h, assets, art, image,
                    () => image(pet ??= FormattableString.Invariant($"img://{made.Host.Id}:avatar/{PetSystemWindow.PetWidth}/{PetSystemWindow.PetHeight}")), missing));
            },
            kit =>
            {
                var page = new PhonePetWindow(kit) { FigureOf = (w, h) => made is { } m ? FormattableString.Invariant($"img://{m.Host.Id}:avatar/{w}/{h}") : null };
                c.Native = page.View;
                return (new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; }), page);
            }));
    }
}
