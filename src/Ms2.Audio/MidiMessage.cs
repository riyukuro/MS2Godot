namespace Ms2.Audio;

/// <summary>
/// CMidiMessage (client/ms2/midimessage.cpp:59-135): packed 24-bit General MIDI short messages sent to winmm's
/// midiOutShortMsg (Unk_MidiDevice::SendShort @0x140d75890) and scheduled by CMidiOutput (@0x140d75fc0).
/// </summary>
public static class MidiMessage
{
    /// <summary>CMidiMessage::NoteOn @0x140d75450 (midimessage.cpp:59): 0x90 | ch, note, velocity.</summary>
    public static uint NoteOn(int ch, int note, int vel) =>
        (uint)((ch & 0xf) | 0x90 | ((note & 0xff) << 8) | ((vel & 0xff) << 16));

    /// <summary>CMidiMessage::NoteOff @0x140d754a0 (midimessage.cpp:65): 0x80 | ch, note, velocity.</summary>
    public static uint NoteOff(int ch, int note, int vel) =>
        (uint)((ch & 0xf) | 0x80 | ((note & 0xff) << 8) | ((vel & 0xff) << 16));

    /// <summary>CMidiMessage::ProgramChange @0x140d754f0 (midimessage.cpp:71): remaps GM programs 0x29->0x28, 0x2b->0x2a,
    /// 0x4c->0x4b before packing 0xc0 | ch, prog.</summary>
    public static uint ProgramChange(int ch, int prog)
    {
        if (prog == 0x29) prog = 0x28;
        else if (prog == 0x2b) prog = 0x2a;
        else if (prog == 0x4c) prog = 0x4b;
        return (uint)((ch & 0xf) | 0xc0 | ((prog & 0xff) << 8));
    }

    /// <summary>CMidiMessage::ControlChange @0x140d75560 (midimessage.cpp:83): 0xb0 | ch, ctrl, val.</summary>
    public static uint ControlChange(int ch, int ctrl, int val) =>
        (uint)((ch & 0xf) | 0xb0 | ((ctrl & 0xff) << 8) | ((val & 0xff) << 16));

    /// <summary>CMidiMessage::PitchBend @0x140d755b0 (midimessage.cpp:89): 0xe0 | ch, lsb, msb.</summary>
    public static uint PitchBend(int ch, int lsb, int msb) =>
        (uint)((ch & 0xf) | 0xe0 | ((lsb & 0xff) << 8) | ((msb & 0xff) << 16));

    /// <summary>CMidiMessage::SetVolume @0x140d75600 (midimessage.cpp:95): CC 7 channel volume.</summary>
    public static uint SetVolume(int ch, int val) =>
        (uint)((ch & 0xf) | 0xb0 | (7 << 8) | ((val & 0xff) << 16));

    /// <summary>CMidiMessage::AllNotesOff @0x140d75640 (midimessage.cpp:101): CC 0x7b.</summary>
    public static uint AllNotesOff(int ch) =>
        (uint)((ch & 0xf) | 0xb0 | (0x7b << 8));

    /// <summary>CMidiMessage::ResetControllers @0x140d75670 (midimessage.cpp:107): CC 0x79.</summary>
    public static uint ResetControllers(int ch) =>
        (uint)((ch & 0xf) | 0xb0 | (0x79 << 8));

    /// <summary>CMidiMessage::SetChannel @0x140d756a0 (midimessage.cpp:113): replaces the low nibble.</summary>
    public static uint SetChannel(uint msg, int ch) => (msg & 0xfffffff0u) | (uint)(ch & 0xf);

    /// <summary>CMidiMessage::IsNote @0x140d756e0 (midimessage.cpp:120): NoteOn (0x90) or NoteOff (0x80).</summary>
    public static bool IsNote(uint msg) { uint cmd = msg & 0xf0u; return cmd == 0x90u || cmd == 0x80u; }

    /// <summary>CMidiMessage::IsProgramChange @0x140d75720 (midimessage.cpp:129): ProgramChange (0xc0).</summary>
    public static bool IsProgramChange(uint msg) => (msg & 0xf0u) == 0xc0u;
}
