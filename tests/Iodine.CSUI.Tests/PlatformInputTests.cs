using System.Text;
using SDL;

namespace Iodine.CSUI.Tests;

/// <summary>SDL's keys, modifiers and typed text in the framework's terms. Runs without opening a window.</summary>
public class PlatformInputTests
{
    [Fact]
    public void Scancodes_map_to_keys_by_position()
    {
        Assert.Equal(Key.A, SdlInput.MapScancode(SDL_Scancode.SDL_SCANCODE_A));
        Assert.Equal(Key.Z, SdlInput.MapScancode(SDL_Scancode.SDL_SCANCODE_Z));
        // SDL numbers the digit row 1..9 then 0, as the keys sit.
        Assert.Equal(Key.D1, SdlInput.MapScancode(SDL_Scancode.SDL_SCANCODE_1));
        Assert.Equal(Key.D9, SdlInput.MapScancode(SDL_Scancode.SDL_SCANCODE_9));
        Assert.Equal(Key.D0, SdlInput.MapScancode(SDL_Scancode.SDL_SCANCODE_0));
        Assert.Equal(Key.F12, SdlInput.MapScancode(SDL_Scancode.SDL_SCANCODE_F12));
        Assert.Equal(Key.Numpad1, SdlInput.MapScancode(SDL_Scancode.SDL_SCANCODE_KP_1));
        Assert.Equal(Key.Numpad0, SdlInput.MapScancode(SDL_Scancode.SDL_SCANCODE_KP_0));
        Assert.Equal(Key.Enter, SdlInput.MapScancode(SDL_Scancode.SDL_SCANCODE_KP_ENTER));
        Assert.Equal(Key.SuperRight, SdlInput.MapScancode(SDL_Scancode.SDL_SCANCODE_RGUI));
        Assert.Equal(Key.Grave, SdlInput.MapScancode(SDL_Scancode.SDL_SCANCODE_GRAVE));
        Assert.Equal(Key.Unknown, SdlInput.MapScancode(SDL_Scancode.SDL_SCANCODE_F24));
    }

    [Fact]
    public void Either_side_of_a_modifier_counts()
    {
        Assert.Equal(Modifiers.Shift | Modifiers.Super, SdlInput.Mods(SDL_Keymod.SDL_KMOD_RSHIFT | SDL_Keymod.SDL_KMOD_LGUI));
        Assert.Equal(Modifiers.Control | Modifiers.Alt, SdlInput.Mods(SDL_Keymod.SDL_KMOD_LCTRL | SDL_Keymod.SDL_KMOD_RALT | SDL_Keymod.SDL_KMOD_CAPS));
        Assert.Equal(Modifiers.None, SdlInput.Mods(SDL_Keymod.SDL_KMOD_NUM));
    }

    static string Decode(string s) => Decode(Encoding.UTF8.GetBytes(s));

    static string Decode(byte[] utf8)
    {
        var sb = new StringBuilder();
        ReadOnlySpan<byte> span = utf8;
        while (SdlInput.NextRune(ref span, out var r)) sb.Append(r.ToString()).Append('|');
        return sb.ToString();
    }

    [Fact]
    public void Typed_text_arrives_whole_character_by_character()
    {
        // A character outside the BMP is one event, not two halves or a truncated one.
        Assert.Equal("😀|", Decode("😀"));
        Assert.Equal("é|中|a|", Decode("é中a"));
        // Control characters are keys, not text; malformed bytes are dropped.
        Assert.Equal("a|b|", Decode([(byte)'a', 0x0D, 0xFF, (byte)'b']));
    }

    [Fact]
    public void Composition_offsets_convert_from_code_points_to_UTF16()
    {
        const string s = "a😀b";
        Assert.Equal(0, SdlInput.Utf16Offset(s, 0));
        Assert.Equal(1, SdlInput.Utf16Offset(s, 1));
        Assert.Equal(3, SdlInput.Utf16Offset(s, 2));   // past the surrogate pair
        Assert.Equal(4, SdlInput.Utf16Offset(s, 3));
        Assert.Equal(4, SdlInput.Utf16Offset(s, int.MaxValue));
    }
}
