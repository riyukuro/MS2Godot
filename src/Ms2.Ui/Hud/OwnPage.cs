namespace Ms2.Ui.Hud;

/// <summary>A page whose address stands in the client itself: it opens without a question (<see cref="WebQuestions"/>). Nobody else
/// can make one, so no address of a server gets this way out.</summary>
public sealed class OwnPage
{
    /// <summary>HandleExternalBlockButton @0x1419fccb0 (uimessagebox.cpp:1581-1611), type 0.</summary>
    public static readonly OwnPage Certify = new("http://maplestory2.nexon.com/Auth/Certify");
    /// <summary>The same, type 1.</summary>
    public static readonly OwnPage Identification = new("http://maplestory2.nexon.com/auth/identification");
    /// <summary>OnFoundersMsgBoxResult.</summary>
    public static readonly OwnPage Founders = new("http://maplestory2.nexon.net/founders");

    public string Url { get; }
    OwnPage(string url) { Url = url; }
    public override string ToString() => Url;
}
