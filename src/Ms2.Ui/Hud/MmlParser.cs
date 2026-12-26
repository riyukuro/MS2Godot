namespace Ms2.Ui.Hud;

/// <summary>MMLToken (client/ms2/mmltoken.h, 0x30 bytes): one event of an MML text. <see cref="Type"/> 0 note, 1 rest, 2 control change (Pitch the
/// controller, Value its value), 4 pitch bend, 5 motion event (Pitch 0 tempo, 1 the motion id); <see cref="Time"/> is the duration in ms.</summary>
public sealed class MmlToken
{
    public int Type, Pitch, Value;
    public double Time;
}

/// <summary>
/// MMLParser (client/ms2/mmltoken.cpp, 0x140d7e660-0x140d81400): turns the Music Macro Language text of a score ("T120 O4 L8 CDEFGAB>C ...")
/// into <see cref="MmlToken"/>s. Parse @0x140d7e780, Classify @0x140d7faf0, ParseNumber @0x140d7fc50, ParseNote @0x140d7fd80, NoteLengthToMs
/// @0x140d7ff80. Commands: A-G note (+ / - sharp / flat), N number note, R rest, O octave 0..8, L length 1..64 (a dot after it), V volume 0..15,
/// T tempo 32..255 (ignored with <see cref="FixedTempo"/>), &gt; / &lt; octave up / down, &amp; tie, S sustain pedal, Y controller,I pitch bend,
/// M motion, P tempo event.
/// </summary>
public sealed class MmlParser
{
    public int Octave = 4, Tempo = 120, Volume = 8, Length = 4;
    public bool Dotted, FixedTempo;
    /// <summary>The global client's parser (GMS2 @0x140733950): Y (controller) and I (pitch bend) are no commands there, each of their
    /// characters is skipped like any unknown one.</summary>
    public bool NoControllers;
    public string Text = "";
    public readonly List<MmlToken> Tokens = new();

    public MmlParser() { }
    public MmlParser(string text) { Text = text ?? ""; }

    /// <summary>Reset @0x140d7e6d0: octave 4, tempo 120, length 4, volume 8, no tokens.</summary>
    public void Reset()
    {
        Tempo = 0x78; Octave = 4; Length = 4; Volume = 8; Dotted = false;
        Tokens.Clear();
    }

    /// <summary>Classify @0x140d7faf0: the command class of a character (0 = ignored).</summary>
    public static int Classify(char c) => c switch
    {
        >= 'A' and <= 'G' or >= 'a' and <= 'g' => 1,
        'N' or 'n' => 2,
        'R' or 'r' => 4,
        'O' or 'o' => 5,
        'L' or 'l' => 6,
        'V' or 'v' => 7,
        'T' or 't' => 8,
        '>' => 9,
        '<' => 10,
        '&' => 0xb,
        'Y' or 'y' => 0xd,
        'I' or 'i' => 0xf,
        'S' or 's' => 0xe,
        'M' or 'm' => 0x10,
        'P' or 'p' => 0x11,
        _ => 0,
    };

    /// <summary>ParseNumber @0x140d7fc50: the digits at <paramref name="p"/> (atoi of the whole prefix) and their count.</summary>
    public static int ParseNumber(string s, int p, out int value)
    {
        int n = 0;
        while (p + n < s.Length && s[p + n] is >= '0' and <= '9') n++;
        value = 0;
        if (n == 0) return 0;
        long v = 0;
        for (int i = 0; i < n; i++) { v = v * 10 + (s[p + i] - '0'); if (v > int.MaxValue) v = int.MaxValue; }
        value = (int)v;
        return n;
    }

    /// <summary>ParseNote @0x140d7fd80: a note letter and its optional + / -; the semitone (C 0xc, D 0xe, E 0x10, F 0x11, G 0x13, A 0x15, B 0x17) and the length used.</summary>
    public static int ParseNote(string s, int p, out int note)
    {
        switch (char.ToUpperInvariant(s[p]))
        {
            case 'C': note = 0xc; break;
            case 'D': note = 0xe; break;
            case 'E': note = 0x10; break;
            case 'F': note = 0x11; break;
            case 'G': note = 0x13; break;
            case 'A': note = 0x15; break;
            case 'B': note = 0x17; break;
            default: note = -1; return 0;
        }
        if (p + 1 < s.Length)
        {
            if (s[p + 1] == '+') { note++; return 2; }
            if (s[p + 1] == '-') { note--; return 2; }
        }
        return 1;
    }

    /// <summary>NoteLengthToMs @0x140d7ff80: 60000 / tempo / length * 4 (times 1.5 dotted).</summary>
    public double NoteLengthToMs(int length, bool dotted)
    {
        if (length == 0) return 0.0;
        double t = 60000.0 / Tempo / length * 4.0;
        return dotted ? t * 1.5 : t;
    }

    int ToMidiNote(int note) => Octave * 12 + note;

    /// <summary>A tied note joins the previous token of the same pitch and volume (the tie flag is spent when it did).</summary>
    bool TryTie(ref bool tie, MmlToken t)
    {
        if (tie && Tokens.Count > 0 && Tokens[^1] is { } prev && prev.Pitch == t.Pitch && prev.Value == t.Value)
        {
            prev.Time += t.Time;
            tie = false;
            return true;
        }
        return false;
    }

    /// <summary>Parse @0x140d7e780.</summary>
    public void Parse()
    {
        Reset();
        string s = Text;
        if (s.Length == 0) return;
        bool tie = false;
        int pos = 0;
        char At(int i) => i < s.Length ? s[i] : '\0';
        while (pos < s.Length)
        {
            int cls = Classify(s[pos]);
            if (NoControllers && cls is 0xd or 0xf) cls = 0;
            if (cls == 1 || cls == 4)
            {
                int note = 0xc;
                bool dotted = Dotted;
                if (cls == 1)
                {
                    int used = ParseNote(s, pos, out note);
                    if (used == 0) { pos++; continue; }
                    pos += used;
                }
                else { pos++; note = 0xc; }
                int digits = ParseNumber(s, pos, out int length);
                if (digits == 0) length = Length; else dotted = false;
                pos += digits;
                if (At(pos) == '.') { pos++; dotted = true; }
                var t = new MmlToken { Time = NoteLengthToMs(length, dotted) };
                if (cls == 1) { t.Type = 0; t.Pitch = ToMidiNote(note); t.Value = Volume << 3; }
                else { t.Type = 1; t.Pitch = 0xc; t.Value = 0; }
                if (TryTie(ref tie, t)) continue;
                Tokens.Add(t);
            }
            else if (cls == 2)
            {
                pos++;
                int used = ParseNumber(s, pos, out int v);
                if (used == 0) continue;
                pos += used;
                int pitch = v + 0xc;
                if (pitch < 0xc || pitch > 0x77) continue;
                var t = new MmlToken { Time = NoteLengthToMs(Length, Dotted), Type = 0, Pitch = pitch, Value = Volume << 3 };
                if (TryTie(ref tie, t)) continue;
                Tokens.Add(t);
            }
            else if (cls == 5)
            {
                pos++;
                int used = ParseNumber(s, pos, out int v);
                if (used == 0) continue;
                pos += used;
                if (v >= 0 && v <= 8) Octave = v;
            }
            else if (cls == 6)
            {
                pos++;
                int used = ParseNumber(s, pos, out int v);
                if (used == 0) continue;
                pos += used;
                if (At(pos) == '.') { pos++; Dotted = true; } else Dotted = false;
                if (v >= 1 && v <= 0x40) Length = v;
            }
            else if (cls == 7)
            {
                pos++;
                int used = ParseNumber(s, pos, out int v);
                if (used == 0) continue;
                pos += used;
                if (v >= 0 && v <= 0xf) Volume = v;
            }
            else if (cls == 8)
            {
                pos++;
                int used = ParseNumber(s, pos, out int v);
                if (used == 0) continue;
                pos += used;
                if (!FixedTempo && v >= 0x20 && v <= 0xff) Tempo = v;
            }
            else if (cls == 9) { pos++; Octave = Math.Clamp(Octave + 1, 0, 8); }
            else if (cls == 10) { pos++; Octave = Math.Clamp(Octave - 1, 0, 8); }
            else if (cls == 0xb) { pos++; tie = true; continue; }
            else if (cls == 0xe)
            {
                pos++;
                int used = ParseNumber(s, pos, out int v);
                if (used == 0) continue;
                pos += used;
                Tokens.Add(new MmlToken { Type = 2, Time = 0, Pitch = 0x40, Value = v > 0 ? 0x7f : 0 });
            }
            else if (cls == 0x10)
            {
                pos++;
                int used = ParseNumber(s, pos, out int v);
                if (used == 0) continue;
                pos += used;
                Tokens.Add(new MmlToken { Type = 5, Time = 0, Pitch = 1, Value = v });
            }
            else if (cls == 0x11)
            {
                pos++;
                int used = ParseNumber(s, pos, out int v);
                if (used == 0) continue;
                pos += used;
                if (v >= 0x20 && v <= 0xff) Tokens.Add(new MmlToken { Type = 5, Time = 0, Pitch = 0, Value = v });
            }
            else if (cls == 0xd || cls == 0xf)
            {
                pos++;
                int used = ParseNumber(s, pos, out int a);
                if (used == 0) continue;
                pos += used;
                if (At(pos) != ',') continue;
                pos++;
                int used2 = ParseNumber(s, pos, out int b);
                if (used2 == 0) continue;
                pos += used2;
                Tokens.Add(new MmlToken { Type = cls == 0xd ? 2 : 4, Time = 0, Pitch = a, Value = b });
            }
            else pos++;
            tie = false;
        }
    }
}

/// <summary>
/// CInstrumentManager::ParseLine (instrumentmanager.cpp, @0x140d08660): the time cursor of one score line. A note over 1 ms advances it by its length,
/// a rest advances it, a note or rest before <c>now</c> only advances it; the percussion lines other than the first are skipped (the cursor stays at the start).
/// </summary>
public static class MmlScore
{
    /// <summary>The end of <paramref name="line"/> in ms (the cursor ParseLine returns) for a score that starts at <paramref name="start"/>.</summary>
    public static uint EndOfLine(string line, int percussion, double start, double now, bool first)
    {
        double cursor = start;
        if (percussion != 0 && !first) return (uint)cursor;
        var p = new MmlParser(line);
        p.Parse();
        foreach (var t in p.Tokens)
        {
            if (first && t.Type == 5) continue;
            if (t.Type is 2 or 4) continue;
            if (cursor < now) { cursor += t.Time; continue; }
            if (t.Type == 1) cursor += t.Time;
            else if (t.Type == 0 && t.Time > 1.0) cursor += t.Time;
        }
        return (uint)cursor;
    }

    /// <summary>PlayScoreText's total: the latest end of every line (lines split by ':'); the first line is the melody.</summary>
    public static uint EndOfText(string text, int percussion, double start, double now)
    {
        uint last = (uint)start;
        var lines = (text ?? "").Split(':');
        for (int i = 0; i < lines.Length; i++) last = Math.Max(last, EndOfLine(lines[i], percussion, start, now, i == 0));
        return last;
    }
}
