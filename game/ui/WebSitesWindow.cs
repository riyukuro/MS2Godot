using Ms2.Ui.Phone;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>The window of the sites that open without a question, opened from the options' Windows section.</summary>
static class WebSitesWindow
{
    public const string NodeName = "WebSitesLayer";

    public static OwnWindow Open() => OwnWindow.Open(NodeName, new WebSitesView(WebBrowser.Questions.Sites));
}
