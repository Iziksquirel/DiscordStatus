using System.Buffers.Binary;
using System.Runtime.InteropServices;
using ChaosGate;

namespace DiscordStatus;

/// <summary>
/// Opens the sharing options with the square button on the game's Status screen, in the box at its bottom.
/// The code is in dev/status_page.asm. It is only put in when all the game code that it relies on looks exactly as in
/// client 0.1.825a; in any other version the Status screen stays as it is and the options are in the plugin's settings only.
/// </summary>
internal sealed unsafe class StatusPage : IDisposable
{
    private const string TextSignature = "55 56 57 53 48 81 EC D8 00 00 00 48 8D AC 24 80 00 00 00 0F 29 75 40 48 C7 45 38 FE FF FF FF 0F 28 F3 44 89 C3 48 89 D6 48 89 CF 41 B8 00 20 00 00";
    private const long Text = 0x140703D60;           // where that is in 0.1.825a; the other addresses below are too
    private const string NotesKey = "ChaosGate.DiscordStatus.Page";

    // The table at the end of the blocks: 0 = the notes, else a game address
    private static readonly long[] Table =
    [
        0, 0x1406A4450, 0x1406A7031, 0x1406B6425, 0x140692B05, 0x140703980, 0x140703D60,
        0x140C0EBC0, 0x1407EC800, 0x14074EE70, 0x1406127F0, 0x1407F4C70, 0x141522958, 0x141522960,
    ];

    // Which block goes where, in the order they are put in. The hint is last, so it shows only once all is ready.
    private static readonly (int Block, long At)[] Places = [(1, 0x1406B6420), (0, 0x1406A702A), (2, 0x140692B00)];

    private readonly List<CodePatch> _patches = new();
    private byte* _notes;

    public bool Added => _patches.Count == Places.Length;

    /// <summary>Puts the page in; returns what happened, for the log. Start with the options as they are saved.</summary>
    public string Add(GameMemory mem, Options options)
    {
        var text = mem.Resolve("discordstatus.text", TextSignature);
        if (text == 0) return "not found";
        foreach (var (at, code) in StatusPageCode.Expected)
        {
            var now = new byte[code.Length];
            if (mem.ReadBytes(text + at, now) != now.Length || !now.AsSpan().SequenceEqual(code)) return $"different at {at:X}";
        }
        nint Real(long address) => (nint)(text + (address - Text));

        // Outlives the plugin, as the blocks do.
        if (!nint.TryParse(Environment.GetEnvironmentVariable(NotesKey), out var notes) || notes == 0)
        {
            notes = (nint)NativeMemory.AllocZeroed(64);
            Environment.SetEnvironmentVariable(NotesKey, notes.ToString());
        }
        _notes = (byte*)notes;
        _notes[0] = 0;
        Options = options;

        var blocks = (byte[])StatusPageCode.Code.Clone();
        int Offset(int i) => BinaryPrimitives.ReadInt32LittleEndian(blocks.AsSpan(i * 4));
        for (var i = 0; i < Table.Length; i++)
            BinaryPrimitives.WriteInt64LittleEndian(blocks.AsSpan(Offset(3) + i * 8), Table[i] == 0 ? notes : Real(Table[i]));
        var cave = mem.WriteCodeCave("status-page", blocks.Length, _ => blocks);
        if (cave == 0) return "no room for the code";

        foreach (var (block, where) in Places)
        {
            var at = Real(where);
            var old = new byte[5];
            if (mem.ReadBytes(at, old) != 5) { Dispose(); return "not readable"; }
            var jump = new byte[5];
            jump[0] = 0xE9;
            BinaryPrimitives.WriteInt32LittleEndian(jump.AsSpan(1), (int)(cave + Offset(block) - (at + 5)));
            var patch = mem.PatchCode(at, old, jump);
            if (patch == null) { Dispose(); return $"not changed at {where:X}"; }
            _patches.Add(patch);
        }
        return "added";
    }

    /// <summary>The options as the page shows them. Only valid after <see cref="Add"/>.</summary>
    public Options Options
    {
        get => new((Share)Math.Min(_notes[2], (byte)2), _notes[3] != 0, _notes[4] != 0);
        set
        {
            _notes[2] = (byte)value.Share;
            _notes[3] = value.ShowArea ? (byte)1 : (byte)0;
            _notes[4] = value.ShowCharacter ? (byte)1 : (byte)0;
        }
    }

    public void Dispose()
    {
        for (var i = _patches.Count - 1; i >= 0; i--) _patches[i].Dispose();
        _patches.Clear();
    }
}
