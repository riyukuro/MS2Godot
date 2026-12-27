using System.Globalization;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;

namespace Ms2.Ui.Launch;

public enum RegisterField { None, Id, Password, Again }

/// <summary>
/// The window that makes an account, without its looks (design: the login screen's "Create account"): the three fields, the rules it shows, what
/// is wrong with them, the request and the words for each answer. All of it runs on the game's thread. The password is kept only
/// while the window is open and is never in a text of this class.
/// </summary>
public sealed class RegisterForm
{
    // ---- what it is told and what it tells

    /// <summary>A text by its key (<see cref="RegisterText"/>).</summary>
    public Func<string, string> Text = key => LaunchText.Of(key);
    /// <summary>Sends the request to the login server: id and password as typed.</summary>
    public Func<string, string, CancellationToken, Task<RegisterAnswer>> Send;
    /// <summary>Something that shows is different now.</summary>
    public Action Changed;
    /// <summary>The account is there: the login takes the id over. The player logs in with the password themselves.</summary>
    public Action<string> Made;

    // ---- the fields

    /// <summary>The longest id and password: what the server takes, and never more than the login's own fields, or nobody could log in
    /// with what was made here. A longer text stays in the field and is told, it is not cut without a word.</summary>
    public const int IdRoom = RegisterRules.MaxId < LoginView.IdLength ? RegisterRules.MaxId : LoginView.IdLength,
        PasswordRoom = RegisterRules.MaxPassword < LoginView.PasswordLength ? RegisterRules.MaxPassword : LoginView.PasswordLength;
    /// <summary>What the text fields themselves hold at most.</summary>
    public const int Longest = 128;

    public string Id { get; private set; } = "";
    public string Password { get; private set; } = "";
    public string Again { get; private set; } = "";

    /// <summary>What a field holds now. What was said about it before goes.</summary>
    public void Type(RegisterField field, string text)
    {
        if (Busy || Done || closed) return;
        text ??= "";
        switch (field)
        {
            case RegisterField.Id: Id = text; break;
            case RegisterField.Password: Password = text; break;
            case RegisterField.Again: Again = text; break;
            default: return;
        }
        if (Wrong == field || Wrong == RegisterField.None || Wrong == RegisterField.Again) (Note, Wrong) = ("", RegisterField.None);
        Changed?.Invoke();
    }

    /// <summary>A field is as the rules want it.</summary>
    public bool Good(RegisterField field) => field switch
    {
        // each by itself: the other one is a text that breaks no rule
        RegisterField.Id => !TooLong(field) && RegisterRules.Check(Id, new string('.', RegisterRules.MinPassword)) == null,
        RegisterField.Password => !TooLong(field) && RegisterRules.Check(new string('-', RegisterRules.MinId), Password) == null && !string.Equals(Id, Password, StringComparison.OrdinalIgnoreCase),
        RegisterField.Again => Again.Length > 0 && Again == Password,
        _ => false,
    };

    /// <summary>The mark stands beside a field: as the rules want it, and the server has said nothing else about it.</summary>
    public bool Marked(RegisterField field) => Done || (Good(field) && Wrong != field);

    /// <summary>More than the rule's line under the field allows: the line says so by its colour.</summary>
    public bool TooLong(RegisterField field) => field switch { RegisterField.Id => Id.Length > IdRoom, RegisterField.Password => Password.Length > PasswordRoom, _ => false };

    /// <summary>The rules, one line under each of the first two fields.</summary>
    public string IdRule => Filled(RegisterText.IdRule, RegisterRules.MinId, IdRoom);
    public string PasswordRule => Filled(RegisterText.PasswordRule, RegisterRules.MinPassword, PasswordRoom);

    // ---- the request

    /// <summary>The request is under way: the fields and the button wait.</summary>
    public bool Busy { get; private set; }
    /// <summary>The account is there; the window has nothing more to do.</summary>
    public bool Done { get; private set; }
    /// <summary>What is wrong or what became of the request, "" for nothing.</summary>
    public string Note { get; private set; } = "";
    /// <summary>The field the note is about: it gets the focus.</summary>
    public RegisterField Wrong { get; private set; }
    /// <summary>The request can go out: every field is as it has to be.</summary>
    public bool Ready => !Busy && !Done && Good(RegisterField.Id) && Good(RegisterField.Password) && Good(RegisterField.Again);

    readonly CancellationTokenSource life = new();
    bool closed;

    /// <summary>The button and Enter. What the rules refuse is told here and not sent: a request counts as a try on the server.</summary>
    public async void Submit() => await SubmitAsync();

    internal async Task SubmitAsync()
    {
        if (Busy || Done || closed || Send == null) return;
        if ((RegisterRules.Check(Id, Password) ?? LoginTakes()) is { } broken) { Tell(broken); return; }
        if (Again != Password) { Say(RegisterText.NotTheSame, RegisterField.Again); return; }
        Busy = true;
        Say(RegisterText.Sending, RegisterField.None);
        RegisterAnswer answer;
        try { answer = await Send(Id, Password, life.Token); }
        catch (PasswordHeldException)       // the player was asked and does not want it sent
        {
            if (closed) return;
            Busy = false;
            (Note, Wrong) = ("", RegisterField.None);
            Changed?.Invoke();
            return;
        }
        catch (Exception) { answer = new RegisterAnswer(RegisterStatus.Failed); }
        if (closed) return;
        Busy = false;
        Tell(answer);
        if (Done) Made?.Invoke(Id);
    }

    /// <summary>What the server would take and the login's fields do not hold.</summary>
    RegisterAnswer? LoginTakes() => TooLong(RegisterField.Id) ? new(RegisterStatus.NotAllowed, RegisterRule.IdLength, RegisterRules.MinId, IdRoom)
        : TooLong(RegisterField.Password) ? new(RegisterStatus.NotAllowed, RegisterRule.PasswordLength, RegisterRules.MinPassword, PasswordRoom) : null;

    void Tell(RegisterAnswer answer)
    {
        switch (answer.Status)
        {
            case RegisterStatus.Made:
                Done = true;
                Password = Again = "";
                Say(RegisterText.WasMade, RegisterField.None);
                break;
            case RegisterStatus.Taken: Say(RegisterText.Taken, RegisterField.Id); break;
            case RegisterStatus.NotAllowed: Refused(answer); break;
            case RegisterStatus.Limited: Say(RegisterText.Limited, RegisterField.None); break;
            case RegisterStatus.Closed: Say(RegisterText.Closed, RegisterField.None); break;
            default: Say(RegisterText.Failed, RegisterField.None); break;
        }
    }

    /// <summary>The rule that is broken, with the limits of whoever refused: the server's own may be others than those the window shows.</summary>
    void Refused(RegisterAnswer answer)
    {
        (string key, RegisterField field) = answer.Rule switch
        {
            RegisterRule.IdLength => (RegisterText.IdLength, RegisterField.Id),
            RegisterRule.IdCharacters => (RegisterText.IdLetters, RegisterField.Id),
            RegisterRule.PasswordLength => (RegisterText.PasswordLength, RegisterField.Password),
            RegisterRule.PasswordCharacters => (RegisterText.PasswordLetters, RegisterField.Password),
            RegisterRule.PasswordIsId => (RegisterText.PasswordIsId, RegisterField.Password),
            _ => (RegisterText.NotAllowed, RegisterField.Id),
        };
        int room = answer.Rule switch { RegisterRule.IdLength => LoginView.IdLength, RegisterRule.PasswordLength => LoginView.PasswordLength, _ => int.MaxValue };
        (Note, Wrong) = (Filled(key, answer.Min, Math.Min(answer.Max, room)), field);
        Changed?.Invoke();
    }

    void Say(string key, RegisterField wrong)
    {
        (Note, Wrong) = (Text(key), wrong);
        Changed?.Invoke();
    }

    string Filled(string key, int min, int max) => string.Format(CultureInfo.InvariantCulture, Text(key), min, max);

    /// <summary>The window goes: an answer still under way is not heard, and the password is dropped.</summary>
    public void Close()
    {
        if (closed) return;
        closed = true;
        Password = Again = "";
        Changed = null; Made = null;
        life.Cancel();
        life.Dispose();
    }
}

/// <summary>The texts of <see cref="RegisterForm"/> by their keys; Cancel, OK and Close are the client's (<see cref="LaunchText"/>).</summary>
public static class RegisterText
{
    const string P = "$s_ms2godot_register_";
    public const string Title = P + "title", Id = P + "id", Password = P + "password", Again = P + "again", Send = P + "send",
        IdRule = P + "id_rule", PasswordRule = P + "password_rule", Sending = P + "sending", WasMade = P + "made", Taken = P + "taken",
        IdLength = P + "id_length", IdLetters = P + "id_letters", PasswordLength = P + "password_length", PasswordLetters = P + "password_letters",
        PasswordIsId = P + "password_is_id", NotTheSame = P + "not_the_same", NotAllowed = P + "not_allowed", Limited = P + "limited",
        Closed = P + "closed", Failed = P + "failed", Show = P + "show";

    /// <summary>The question before a password goes out without the protection the server gave it before (<see cref="PasswordConsent"/>).</summary>
    const string L = "$s_ms2godot_login_";
    public const string PlainAsk = L + "plain_ask", MovedAsk = L + "moved_ask", PlainNo = L + "plain_no", PlainYes = L + "plain_yes";

    /// <summary>That question: <paramref name="movedTo"/> is the other https host, null when the password would go unprotected; <paramref name="tables"/> has the
    /// texts of the player's language.</summary>
    public static string Question(string movedTo, bool streaming, Func<string, string> tables) => movedTo == null ? LaunchText.Of(PlainAsk, tables)
        : string.Format(System.Globalization.CultureInfo.InvariantCulture, LaunchText.Of(MovedAsk, tables), Ms2.Formats.Options.StreamerMode.ServerAddress(EndOf(movedTo), streaming));

    /// <summary>A long host by its end, which says whose it is.</summary>
    static string EndOf(string host) => host.Length <= MostLetters ? host : "\u2026" + host[^(MostLetters - 1)..];
    const int MostLetters = 40;
}
