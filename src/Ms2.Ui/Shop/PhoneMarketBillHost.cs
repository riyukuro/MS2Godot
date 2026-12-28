using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;

namespace Ms2.Ui.Shop;

/// <summary>The phone's page of the bill: the shared host with the two texts of a gift, each seen while it has the focus.</summary>
public sealed class PhoneMarketBillHost : PhoneProgressHost
{
    readonly PhoneMarketBillWindow window;

    public PhoneMarketBillHost(MarketBillDialogController controller, PhoneMarketBillWindow window) : base(controller, window, () => { if (controller.Native == window.View) controller.Native = null; })
    {
        this.window = window;
        window.PlacesChanged = PlaceAgain;
        window.TipOf = controller.TipOf;
        window.View.Focusing = f => window.View.Of(f).visible = true;
        controller.Native = window.View;
    }

    protected override void Built(AsMovieClip e)
    {
        var (name, message) = (TextInput(e, "m_inputGiftCharName", window.NameSize, MarketBillView.NameChars), TextInput(e, "m_inputGiftMsg", window.MessageSize, MarketBillView.MessageChars));
        window.View.TakeFields(name, message, Player, Listen);
        window.View.Style(BillField.Message, window.MessageSize, window.MessagePitch);
        foreach (var f in new[] { name, message })
        {
            f.visible = false;
            Listen(f, "focusOut", _ => f.visible = false);
        }
        base.Built(e);
    }

    protected override void Placed(double x, double y, double scale)
    {
        if (window == null || !window.View.Gifting || window.View.Of(BillField.Message) is not { } message) return;
        PlaceField(window.View.Of(BillField.Name), window.TextBoxOf(BillField.Name), window.NameSize);
        var box = window.TextBoxOf(BillField.Message);
        message.scaleX = message.scaleY = 1 / scale;
        var at = TextAt(message, box.X, box.Y, window.MessagePitch, window.MessageSize);
        (message.x, message.y) = ((at.X - x) / scale, (at.Y - y) / scale);
        (message.width, message.height) = (box.W + 2 * FieldMargin, box.H + 2 * FieldMargin);
    }
}
