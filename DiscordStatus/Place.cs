using System.Numerics;
using System.Text;

namespace DiscordStatus;

/// <summary>Reads game memory at an address into a buffer; returns the bytes read.</summary>
public delegate int ReadMemory(nint address, Span<byte> into);

public enum PlaceKind { Unknown, Area, Dungeon, Town }

/// <summary>Where the player is and who they are, as the game itself shows it to the player.</summary>
public sealed record Place(PlaceKind Kind, int Server, string AreaName, string Player, int Level, string Class)
{
    private static readonly string[] Symbols = { "Δ", "Θ", "Λ", "Σ", "Ω" };
    private static readonly string[] Towns = { "Mac Anu", "Dun Loireag", "Carmina Gadelica", "Fort Ouph", "Lia Fail", "Net Slum" };
    private static readonly string[] Classes = { "Twin Blade", "Blademaster", "Heavy Blade", "Heavy Axeman", "Long Arm", "Wavemaster" };

    // Offsets for client 0.1.825a. The player's state H is the town object itself, or sits at +0x80 in the field object.
    private const int H_InField = 0x80, H_Valid = 0x190, H_Level = 0x1CC, H_Class = 0x51CA, H_Name = 0x2770;
    private const int S_Words = 0x355C, S_Server = 0x4FD8, S_InDungeon = 0x6E39, T_Town = 0x7D08;

    /// <summary>Field or dungeon: s is the game's field scene.</summary>
    public static Place? FromField(ReadMemory mem, nint s)
    {
        Span<byte> words = stackalloc byte[12];
        Span<byte> one = stackalloc byte[1];
        if (mem(s + S_InDungeon, one) != 1) return null;
        var kind = one[0] != 0 ? PlaceKind.Dungeon : PlaceKind.Area;
        var server = mem(s + S_Server, one) == 1 && one[0] is >= 1 and <= 5 ? one[0] : 0;
        var name = "";
        if (mem(s + S_Words, words) == 12
            && AreaWords.Find(BitConverter.ToInt32(words), BitConverter.ToInt32(words[4..]), BitConverter.ToInt32(words[8..])) is { } area)
        {
            if (server == 0 || (area.Servers & (1 << (server - 1))) == 0)
                server = BitOperations.PopCount((uint)area.Servers) == 1 ? BitOperations.TrailingZeroCount(area.Servers) + 1 : 0;
            // Three words that no server has together are not an area name.
            if (area.Servers != 0) name = area.Name;
        }
        return Who(mem, s + H_InField, new Place(kind, server, name, "", 0, ""));
    }

    /// <summary>Root town: t is the game's town scene.</summary>
    public static Place? FromTown(ReadMemory mem, nint t)
    {
        Span<byte> two = stackalloc byte[2];
        if (mem(t + T_Town, two) != 2) return null;
        int n = BitConverter.ToUInt16(two);
        if (n is < 1 or > 6) return null;
        return Who(mem, t, new Place(PlaceKind.Town, n <= 5 ? n : 0, Towns[n - 1], "", 0, ""));
    }

    private static Place Who(ReadMemory mem, nint h, Place p)
    {
        Span<byte> b = stackalloc byte[24];
        if (mem(h + H_Valid, b[..1]) != 1 || (b[0] & 1) == 0) return p;
        if (mem(h + H_Level, b[..2]) == 2 && BitConverter.ToUInt16(b) is >= 1 and <= 200 and var level) p = p with { Level = level };
        if (mem(h + H_Class, b[..1]) == 1 && b[0] < Classes.Length) p = p with { Class = Classes[b[0]] };
        if (mem(h + H_Name, b) == 24)
        {
            long cap = BitConverter.ToInt64(b), ptr = BitConverter.ToInt64(b[8..]), len = BitConverter.ToInt64(b[16..]);
            if (len is >= 1 and <= 64 && cap >= len && ptr is > 0x10000 and < 0x7FFFFFFFFFFF)
            {
                var text = new byte[len];
                if (mem((nint)ptr, text) == text.Length)
                {
                    var name = Encoding.UTF8.GetString(text);
                    if (!name.Any(c => char.IsControl(c) || c == '\uFFFD')) p = p with { Player = name };
                }
            }
        }
        return p;
    }

    /// <summary>"Izik, Lv 50 Heavy Axeman"</summary>
    public string Character()
    {
        var level = Level > 0 ? $"Lv {Level} {Class}".Trim() : Class;
        return Player != "" && level != "" ? $"{Player}, {level}" : Player + level;
    }

    /// <summary>"Δ: Dungeon", or "Δ: Cursed Imprisoned Altar" when the area is shown.</summary>
    public string Where(bool showArea)
    {
        var kind = Kind switch { PlaceKind.Area => "Area", PlaceKind.Dungeon => "Dungeon", PlaceKind.Town => "Root Town", _ => "" };
        if (kind == "") return "";
        var text = !showArea || AreaName == "" ? kind : Kind == PlaceKind.Dungeon ? AreaName + " (Dungeon)" : AreaName;
        return WithServer(text);
    }

    /// <summary>"Δ: Area Hidden"</summary>
    public string Hidden() => WithServer("Area Hidden");

    private string WithServer(string text) => Server is >= 1 and <= 5 ? $"{Symbols[Server - 1]}: {text}" : text;
}
