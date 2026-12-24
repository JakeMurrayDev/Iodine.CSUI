using System.Collections.Concurrent;

namespace Iodine.CSUI.Flotilla;

/// <summary>Draws every picture the server has, each from its number alone, the first time it is asked for.</summary>
sealed class Artist
{
    /// <summary>A portrait is larger than the picture a camera makes of it, which moves about in it.</summary>
    public const int PortraitWidth = Call.Width + (2 * PortraitMargin), PortraitHeight = Call.Height + (2 * PortraitMargin), PortraitMargin = 24;

    static readonly Rgba[] s_inks =
    [
        Rgba.Hex(0xE8593A), Rgba.Hex(0xF2A541), Rgba.Hex(0xF3D34A), Rgba.Hex(0x6BBF59), Rgba.Hex(0x2BA89A), Rgba.Hex(0x3E8EDE), Rgba.Hex(0x7A6BE0), Rgba.Hex(0xD66BA0),
    ];

    readonly ConcurrentDictionary<Media, byte[]> _drawn = new();

    public byte[] Draw(Media media) => _drawn.GetOrAdd(media, static m => m.Kind switch
    {
        MediaKind.Avatar => Pictures.Png(Avatar(m.Number)),
        MediaKind.Emoji when World.IsAnimated(m.Number) => Pictures.Png([.. Enumerable.Range(0, 16).Select(i => Emoji(m.Number, i / 16f))], 60),
        MediaKind.Emoji => Pictures.Png(Emoji(m.Number, 0)),
        MediaKind.Sticker => Pictures.Png([.. Enumerable.Range(0, 12).Select(i => Boat(m.Number, i / 12f))], 80),
        MediaKind.Gif => Pictures.Gif([.. Enumerable.Range(0, 12).Select(i => Sea(m.Number, 240, 160, i / 12f))], 90),
        MediaKind.Photo => Pictures.Png(Sea(m.Number, 800, World.PhotoHeight(m.Number), 0)),
        MediaKind.Portrait => Pictures.Png(Portrait(m.Number)),
        _ => [],
    });

    static Rgba Ink(int n) => s_inks[(n & int.MaxValue) % s_inks.Length];

    static Rgba Mix(Rgba a, Rgba b, float t) => new(a.R + ((b.R - a.R) * t), a.G + ((b.G - a.G) * t), a.B + ((b.B - a.B) * t), a.A + ((b.A - a.A) * t));

    /// <summary>A sail on the sea, in colors of the person's own.</summary>
    static Sheet Avatar(int person)
    {
        const int Side = 80;
        var (sheet, chance) = (new Sheet(Side, Side), new Random(person));
        int ink = chance.Next(64);
        Rgba sky = Mix(Ink(ink), Rgba.White, 0.55f), sea = Mix(Ink(ink + 3 + chance.Next(3)), Rgba.Black, 0.35f), sail = chance.Next(3) == 0 ? Ink(ink + 1) : Rgba.Hex(0xFFF8EC);
        float level = 50 + chance.Next(12), lean = chance.Next(-9, 10), mast = 34 + chance.Next(12);
        sheet.Fill(static (_, _) => -1, sky);
        sheet.Fill(Sheet.Disc(12 + chance.Next(56), 14 + chance.Next(14), 6 + chance.Next(5)), Rgba.Hex(0xFFF3C4));
        sheet.Fill(Sheet.Shape(new(mast + 2, 14), new(mast + 24 + lean, level - 3), new(mast + 2, level - 3)), sail);
        sheet.Fill(Sheet.Shape(new(mast - 1, 20), new(mast - 1, level - 3), new(mast - 17 + (lean / 2), level - 3)), Mix(sail, sea, 0.25f));
        sheet.Fill(Sheet.Shape(new(mast - 20, level - 1), new(mast + 26, level - 1), new(mast + 17, level + 8), new(mast - 13, level + 8)), Mix(sea, Rgba.Black, 0.45f));
        sheet.Fill((x, y) => level + 5 + (2.2f * MathF.Sin((x / 6) + person)) - y, sea);
        return sheet;
    }

    /// <summary>A round face, a fish, a buoy, a lamp or a star. One that moves bobs and turns once in its time.</summary>
    static Sheet Emoji(int number, float time)
    {
        const int Side = 64;
        var (sheet, chance) = (new Sheet(Side, Side), new Random(number * 7919));
        var ink = Ink(chance.Next(64));
        float turn = time * MathF.Tau, bob = 3 * MathF.Sin(turn), sway = 4 * MathF.Cos(turn);
        var dark = Mix(ink, Rgba.Black, 0.7f);
        switch (number % 5)
        {
            case 0 or 1:
                sheet.Fill(Sheet.Disc(32, 32 + bob, 27), Mix(ink, Rgba.Black, 0.18f));
                sheet.Fill(Sheet.Disc(32, 31 + bob, 25), ink);
                float open = World.IsAnimated(number) && time is > 0.45f and < 0.55f ? 1 : 4;
                sheet.Fill(Sheet.Oval(23 + (sway / 2), 27 + bob, 3.5f, open), dark);
                sheet.Fill(Sheet.Oval(41 + (sway / 2), 27 + bob, 3.5f, open), dark);
                float smile = 5 + chance.Next(6);
                sheet.Fill((x, y) => MathF.Max(Sheet.Oval(32 + (sway / 2), 38 + bob, 11, smile)(x, y), 38 + bob - y), dark);
                break;
            case 2:
                sheet.Fill(Sheet.Shape(new(50 + sway, 20 + bob), new(62, 12 + bob - sway), new(62, 46 + bob + sway), new(50 + sway, 40 + bob)), dark);
                sheet.Fill(Sheet.Oval(30, 31 + bob, 25, 15), ink);
                sheet.Fill(Sheet.Disc(17, 27 + bob, 4), Rgba.White);
                sheet.Fill(Sheet.Disc(16, 27 + bob, 2), dark);
                break;
            case 3:
                sheet.Fill(Sheet.Shape(new(26 + sway, 6), new(38 + sway, 6), new(48, 44 + bob), new(16, 44 + bob)), ink);
                sheet.Fill((x, y) => MathF.Max(Sheet.Shape(new(26 + sway, 6), new(38 + sway, 6), new(48, 44 + bob), new(16, 44 + bob))(x, y), MathF.Abs(y - 26) - 6), Rgba.White);
                sheet.Fill(Sheet.Box(8, 43 + bob, 48, 13, 6), dark);
                break;
            default:
                var points = new Point[5];
                for (int i = 0; i < 5; i++)
                {
                    float at = (i * MathF.Tau / 5) - (MathF.PI / 2) + (turn / 5);
                    points[i] = new Point(32 + (28 * MathF.Cos(at)), 32 + (28 * MathF.Sin(at)));
                }

                // five darts from the middle make a star
                for (int i = 0; i < 5; i++)
                {
                    float at = (i * MathF.Tau / 5) - (MathF.PI / 2) + (turn / 5);
                    sheet.Fill(Sheet.Shape(points[i], new(32 + (13 * MathF.Cos(at + (MathF.PI / 5))), 32 + (13 * MathF.Sin(at + (MathF.PI / 5)))), new(32, 32),
                        new(32 + (13 * MathF.Cos(at - (MathF.PI / 5))), 32 + (13 * MathF.Sin(at - (MathF.PI / 5))))), ink);
                }

                break;
        }

        return sheet;
    }

    /// <summary>A boat with a flag, riding a wave.</summary>
    static Sheet Boat(int number, float time)
    {
        const int Side = 160;
        var sheet = new Sheet(Side, Side);
        float turn = time * MathF.Tau, up = 5 * MathF.Sin(turn), lean = 7 * MathF.Cos(turn);
        Rgba hull = Ink(number), sail = Mix(Ink(number + 2), Rgba.White, 0.35f), sea = Rgba.Hex(0x2C7DA0);
        sheet.Fill(Sheet.Shape(new(80 + lean, 14 + up), new(136, 98 + up), new(80, 98 + up)), sail);
        sheet.Fill(Sheet.Shape(new(75 + lean, 26 + up), new(75, 98 + up), new(34, 98 + up)), Mix(sail, Rgba.Black, 0.12f));
        sheet.Fill(Sheet.Shape(new(80 + lean, 6 + up), new(104 + lean, 12 + up + (lean / 3)), new(80 + lean, 20 + up)), hull);
        sheet.Fill(Sheet.Shape(new(18, 103 + up), new(142, 103 + up), new(122, 130 + up), new(40, 130 + up)), hull);
        sheet.Fill((x, y) => MathF.Max(122 + (5 * MathF.Sin((x / 13) - turn)) - y, y - 148), sea.WithAlpha(0.92f));
        return sheet;
    }

    /// <summary>The sea under a sky, with a sun and hills.</summary>
    static Sheet Sea(int number, int width, int height, float time)
    {
        var (sheet, chance) = (new Sheet(width, height), new Random(number * 31));
        float level = height * (0.5f + (chance.Next(20) / 100f)), sunX = width * (0.2f + (chance.Next(60) / 100f)), turn = time * MathF.Tau, size = height / 11f;
        Rgba high = Mix(Ink(chance.Next(64)), Rgba.Black, 0.25f), low = Mix(Ink(chance.Next(64)), Rgba.White, 0.45f), deep = Mix(Rgba.Hex(0x0B3C5D), Ink(chance.Next(64)), 0.2f);
        float wide = width / (4f + chance.Next(4)), phase = chance.Next(100);
        sheet.Fill(static (_, _) => -1, (_, y) => Mix(high, low, Math.Clamp(y / level, 0, 1)));
        sheet.Fill(Sheet.Disc(sunX, level - (size * 0.7f), size), Rgba.Hex(0xFFF1C1));
        sheet.Fill((x, y) => level - (height * 0.11f * (1 + MathF.Sin((x / wide) + phase))) - y, Mix(high, Rgba.Black, 0.45f));
        sheet.Fill((_, y) => level - y, (x, y) =>
        {
            float far = (y - level) / (height - level), glint = MathF.Sin((x / (6 + (30 * far))) + (y * 0.9f) + turn) * MathF.Sin((x / 23) - turn);
            return Mix(Mix(low, deep, 0.35f + (0.65f * far)), Rgba.White, glint > 0.55f ? 0.28f * (1 - far) : 0);
        });
        return sheet;
    }

    /// <summary>Someone in front of a camera, with room around the edge for it to move.</summary>
    static Sheet Portrait(int person)
    {
        var (sheet, chance) = (new Sheet(PortraitWidth, PortraitHeight), new Random(person * 13));
        Rgba wall = Mix(Ink(chance.Next(64)), Rgba.Hex(0x1C2A33), 0.72f), skin = Mix(Rgba.Hex(0xF3CBA5), Rgba.Hex(0x5B3A26), chance.Next(100) / 100f), hair = Mix(Rgba.Hex(0x1E1512), Ink(chance.Next(64)), chance.Next(60) / 100f);
        float x = PortraitWidth / 2f, y = PortraitHeight * 0.47f;
        sheet.Fill(static (_, _) => -1, (px, py) => Mix(wall, Rgba.Black, 0.35f * MathF.Abs((px / PortraitWidth) - 0.35f) + (0.2f * py / PortraitHeight)));
        sheet.Fill(Sheet.Box(60 + chance.Next(60), 50, 110, 80, 6), Mix(wall, Rgba.White, 0.16f));
        sheet.Fill(Sheet.Oval(x, PortraitHeight + 30, 170, 130), Ink(chance.Next(64)));
        sheet.Fill(Sheet.Box(x - 24, y + 48, 48, 60, 14), Mix(skin, Rgba.Black, 0.14f));
        sheet.Fill(Sheet.Oval(x, y - 14, 72, 84), hair);
        sheet.Fill(Sheet.Oval(x, y + 4, 58, 72), skin);
        sheet.Fill(Sheet.Oval(x - 22, y - 6, 6, 7), Rgba.Hex(0x231A17));
        sheet.Fill(Sheet.Oval(x + 22, y - 6, 6, 7), Rgba.Hex(0x231A17));
        return sheet;
    }
}
