using System.Text;

using SDL;

namespace Iodine.CSUI.Tests;

/// <summary>SDL's keys, modifiers and typed text in the framework's terms. Runs without opening a window.</summary>
public class PlatformInputTests
{
    [Fact]
    public void Scancodes_map_to_keys_by_position()
    {
        SdlInput.MapScancode(SDL_Scancode.SDL_SCANCODE_A).Should().Be(Key.A);
        SdlInput.MapScancode(SDL_Scancode.SDL_SCANCODE_Z).Should().Be(Key.Z);
        // SDL numbers the digit row 1..9 then 0, as the keys sit.
        SdlInput.MapScancode(SDL_Scancode.SDL_SCANCODE_1).Should().Be(Key.D1);
        SdlInput.MapScancode(SDL_Scancode.SDL_SCANCODE_9).Should().Be(Key.D9);
        SdlInput.MapScancode(SDL_Scancode.SDL_SCANCODE_0).Should().Be(Key.D0);
        SdlInput.MapScancode(SDL_Scancode.SDL_SCANCODE_F12).Should().Be(Key.F12);
        SdlInput.MapScancode(SDL_Scancode.SDL_SCANCODE_KP_1).Should().Be(Key.Numpad1);
        SdlInput.MapScancode(SDL_Scancode.SDL_SCANCODE_KP_0).Should().Be(Key.Numpad0);
        SdlInput.MapScancode(SDL_Scancode.SDL_SCANCODE_KP_ENTER).Should().Be(Key.Enter);
        SdlInput.MapScancode(SDL_Scancode.SDL_SCANCODE_RGUI).Should().Be(Key.SuperRight);
        SdlInput.MapScancode(SDL_Scancode.SDL_SCANCODE_GRAVE).Should().Be(Key.Grave);
        SdlInput.MapScancode(SDL_Scancode.SDL_SCANCODE_F24).Should().Be(Key.Unknown);
    }

    [Fact]
    public void Either_side_of_a_modifier_counts()
    {
        SdlInput.Mods(SDL_Keymod.SDL_KMOD_RSHIFT | SDL_Keymod.SDL_KMOD_LGUI).Should().Be(Modifiers.Shift | Modifiers.Super);
        SdlInput.Mods(SDL_Keymod.SDL_KMOD_LCTRL | SDL_Keymod.SDL_KMOD_RALT | SDL_Keymod.SDL_KMOD_CAPS).Should().Be(Modifiers.Control | Modifiers.Alt);
        SdlInput.Mods(SDL_Keymod.SDL_KMOD_NUM).Should().Be(Modifiers.None);
    }

    static string Decode(string s) => Decode(Encoding.UTF8.GetBytes(s));

    static string Decode(byte[] utf8)
    {
        var sb = new StringBuilder();
        ReadOnlySpan<byte> span = utf8;
        while (SdlInput.NextRune(ref span, out var r))
        {
            sb.Append(r.ToString()).Append('|');
        }

        return sb.ToString();
    }

    [Fact]
    public void Typed_text_arrives_whole_character_by_character()
    {
        // A character outside the BMP is one event, not two halves or a truncated one.
        Decode("😀").Should().Be("😀|");
        Decode("é中a").Should().Be("é|中|a|");
        // Control characters are keys, not text; malformed bytes are dropped.
        Decode([(byte)'a', 0x0D, 0xFF, (byte)'b']).Should().Be("a|b|");
    }

    [Fact]
    public void Composition_offsets_convert_from_code_points_to_UTF16()
    {
        const string s = "a😀b";
        SdlInput.Utf16Offset(s, 0).Should().Be(0);
        SdlInput.Utf16Offset(s, 1).Should().Be(1);
        SdlInput.Utf16Offset(s, 2).Should().Be(3);   // past the surrogate pair
        SdlInput.Utf16Offset(s, 3).Should().Be(4);
        SdlInput.Utf16Offset(s, int.MaxValue).Should().Be(4);
    }
}
