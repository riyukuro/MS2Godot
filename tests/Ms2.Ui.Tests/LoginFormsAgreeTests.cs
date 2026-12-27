using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The client's own login form and ours, each over the real controller and given the same keys: what is written, what is sent and
/// which line has the keys must be the same after every step. The one wanted difference: after a refusal the client's form has the keys in no
/// line, ours in the one written last.</summary>
[DataFixture]
public class LoginFormsAgreeTests
{
    static readonly PerDataSet<MovieSource> srcBySet = new();
    static MovieSource Source() => srcBySet.Value ??= TestData.Movies(new PackSet(DataSets.Dir()));

    sealed class Form
    {
        public readonly LoginDialogController C = new();
        readonly Player p;
        readonly LoginWindowHost own;
        readonly TextClipboard clipboard = new();
        int connects;
        readonly List<bool> saved = new();

        public Form(bool native, string id)
        {
            C.SavedId = id;
            C.Connect += () => { connects++; C.Popdown(); };
            C.SaveIdChanged += saved.Add;
            if (native) p = (own = new LoginWindowHost(C)).Player;
            else (_, p) = Source().Open(C.Movie, r => r.Budget = 20_000_000);
            (p.StageW, p.StageH, p.Clipboard) = (1280, 720, clipboard);
            p.Translate = k => k.TrimStart('$');
            Assert.That(new UiHost(p, C, new UiModel(null)).Load(), Is.True);
            Run(30);
        }

        void Run(int frames) { for (int i = 0; i < frames; i++) { p.Tick(); own?.Advance(1 / 60.0); } }

        string Keys()
        {
            for (var o = p.Focus as AsDisplayObject; o != null; o = o.Parent) if (o.InstanceName is "m_inputID" or "m_inputPW") return o.InstanceName;
            return "none";
        }

        public string Do(string step)
        {
            switch (step.Split(' ')[0])
            {
                case "enter": C.EnterKey(); Run(3); break;
                case "tab": C.TabKey(); Run(3); break;
                case "press": p.MouseMove(640, 668); Run(8); p.MouseButton(true, 0); Run(3); p.MouseButton(false, 0); Run(3); break;
                case "gone": Run(60); break;
                case "refused": C.ShowConnectFailure(); Run(60); break;
                case "all": p.Key(65, 0, true, ctrl: true); p.Key(65, 0, false); break;
                case "copy": clipboard.SetText("before"); p.Key(67, 0, true, ctrl: true); p.Key(67, 0, false); break;
                case "cut": clipboard.SetText("before"); p.Key(88, 0, true, ctrl: true); p.Key(88, 0, false); break;
                case "paste": clipboard.SetText(step[6..]); p.Key(86, 0, true, ctrl: true); p.Key(86, 0, false); break;
                case "back": p.Key(8, 0, true); p.Key(8, 0, false); break;
                case "type": foreach (var ch in step[5..]) { p.Key(0, ch, true, true); p.Key(0, 0, false, true); } break;
                default: throw new ArgumentException(step);
            }
            return $"id [{C.Id}] password [{C.Password}] keys {(step == "refused" ? "-" : Keys())} sent {connects} connecting {C.Connecting} saves {C.SaveId} copied [{clipboard.GetText()}]";
        }
    }

    static readonly string Long = string.Concat(Enumerable.Range(0, 60).Select(i => (char)('a' + i % 26)));
    static readonly (string Name, string Saved, string[] Steps)[] Ways =
    {
        ("empty", "", ["enter", "enter", "tab", "enter", "type x", "enter"]),
        ("the button, empty", "", ["press", "tab", "press", "tab", "type pw", "press"]),
        ("the button, name only", "", ["type someone", "press", "press", "gone", "refused", "press"]),
        ("the button", "someone", ["tab", "type pw", "press", "press", "gone", "press", "refused", "press"]),
        ("name only", "", ["type someone", "enter", "enter", "type pw", "enter", "enter", "gone", "enter", "refused", "enter"]),
        ("a kept name", "someone", ["type pw", "tab", "type pw", "tab", "tab", "enter"]),
        ("refused", "someone", ["tab", "type wrong", "enter", "gone", "refused", "tab", "tab", "all", "type right", "enter", "refused", "enter"]),
        ("too long", "", ["type " + Long, "tab", "type " + Long, "enter"]),
        ("too long, pasted", "", ["paste " + Long, "tab", "paste " + Long, "back", "paste yz", "enter"]),
        ("Hangul", "", ["type \uba54\uc774\ud50c", "tab", "type \uba54\uc774\ud50c", "enter"]),
        ("emoji", "", ["paste " + new string('i', 31) + "\U0001F600", "tab", "paste \U0001F600\U0001F600", "back", "enter"]),
        ("spaces", "", ["type  some one ", "tab", "type  pass word ", "enter"]),
        ("lines", "", ["paste some\r\none", "tab", "paste pass\r\nword", "enter"]),
        ("clipboard", "someone", ["all", "copy", "tab", "type secret", "all", "copy", "cut", "enter"]),
    };
    static IEnumerable<string> Names => Ways.Select(w => w.Name);

    [Test, GameData]
    public void TheSameKeysDoTheSame([ValueSource(nameof(Names))] string way)
    {
        var (_, saved, steps) = Ways.Single(w => w.Name == way);
        Form movie = new(false, saved), own = new(true, saved);
        Assert.Multiple(() =>
        {
            foreach (var step in steps) Assert.That(own.Do(step), Is.EqualTo(movie.Do(step)), $"after \"{step}\"");
        });
    }
}
