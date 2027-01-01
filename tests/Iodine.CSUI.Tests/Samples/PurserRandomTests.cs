using AwesomeAssertions;

using Iodine.CSUI.Purser;
using Iodine.CSUI.Purser.Model;
using Iodine.CSUI.Skins.Windows;
using Iodine.CSUI.Testing;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Purser used at random: keys, presses, typing, drags and waits, and the things a person does with a transaction, in any
/// order. Whatever was done, undoing all of it gives the book it began with, and the window closes at whatever moment it is
/// with nothing left in memory.
/// </summary>
public class PurserRandomTests
{
    static readonly DateOnly Today = new(2026, 12, 18);

    static readonly string[] s_words = ["har", "Kestrel", "12.50", "-3", "gro", "Travel", "x", " ", "1", "9", "rent", "é", "$40", "0"];

    static readonly string[] s_keys =
    [
        "secondary-1", "secondary-2", "secondary-2", "secondary-3", "secondary-4", "secondary-n", "secondary-f", "secondary-z", "secondary-y", "secondary-a",
        "escape", "escape", "enter", "enter", "tab", "tab", "shift-tab", "up", "down", "down", "left", "right", "shift-down", "shift-up", "secondary-down",
        "home", "end", "pageup", "pagedown", "f2", "f2", "space", "delete", "backspace", "alt-down", "shift-pagedown", "secondary-home", "secondary-end",
    ];

    static readonly string[] s_ends = ["enter", "enter", "tab", "shift-tab", "escape", "down", "pagedown", "secondary-1", "secondary-z", "secondary-f"];

    sealed class Person(TestWindow w, Random random)
    {
        const float Width = 1280, Height = 800;

        public List<string> Did { get; } = [];

        public void Act()
        {
            switch (random.Next(125))
            {
                case < 30: Key(Any(s_keys)); break;
                case < 60: PressAny(); break;
                case < 66:
                    var at = Anywhere();
                    Do($"press {at}", () => w.Click(at, random.Next(8) == 0 ? MouseButton.Right : MouseButton.Left));
                    break;
                case < 76: Type(Any(s_words)); break;
                case < 81:
                    var over = Anywhere();
                    int by = random.Next(-600, 600);
                    Do($"wheel {over} {by}", () => w.Wheel(over, by));
                    break;
                case < 84:
                    var (from, to) = (Anywhere(), Anywhere());
                    Do($"drag {from} {to}", () => w.Drag(from, to));
                    break;
                case < 88:
                    var point = Anywhere();
                    Do($"hover {point}", () => w.Hover(point));
                    break;
                case 88:
                    var size = new Size(random.Next(500, 1500), random.Next(380, 900));
                    Do($"resize {size}", () => w.Resize(size));
                    break;
                case < 100: Wait(Any([16, 200, 700, 6000])); break;
                case < 108: EditCell(); break;
                case < 111: Press(Role.Button, "Delete"); break;
                case < 114:
                    Press(Role.Button, "Categorize");
                    Wait(300);
                    Press(Role.MenuItem, Any(["Travel", "Rent"]));
                    break;
                case < 118:
                    Key("secondary-n");
                    Type(Any(s_words));
                    Key("tab");
                    Type("12.5");
                    Key(Any(s_ends));
                    break;
                case < 121: Press(Role.Button, Any(["Split it", "Save the split", "Add a line", "Undo"])); break;
                default:
                    Press(Role.TextField, "Notes");
                    Type(Any(s_words));
                    Press(Role.Button, "Clear the filters");
                    break;
            }
        }

        void EditCell()
        {
            var rows = All().Where(static n => n.Role == Role.Row && n.Children.Count > 5).Skip(1).ToArray();
            if (rows.Length == 0)
            {
                return;
            }

            var cells = Any(rows).Children;
            var cell = cells[random.Next(3, cells.Count)];
            Do($"edit {cell.Name}", () => w.DoubleClick(cell));
            if (random.Next(2) == 0)
            {
                Wait(300);
            }

            Key("secondary-a");
            Type(Any(s_words));
            if (random.Next(4) > 0)
            {
                Key(Any(s_ends));
            }
        }

        void PressAny()
        {
            var all = All().Where(static n => n.Role is Role.Button or Role.CheckBox or Role.Row or Role.Cell or Role.Tab or Role.Option or Role.MenuItem
                or Role.TextField or Role.SearchBox or Role.ComboBox or Role.RadioButton or Role.ColumnHeader or Role.SpinButton or Role.Separator).ToArray();
            if (all.Length == 0)
            {
                return;
            }

            var node = Any(all);
            var modifiers = random.Next(6) switch { 0 => Modifiers.Shift, 1 => Modifiers.Control, _ => Modifiers.None };
            var box = node.Node.WindowBounds().Box;
            var at = new Point(Math.Clamp(box.X + box.Width / 2, 1, Width - 1), Math.Clamp(box.Y + box.Height / 2, 1, Height - 1));
            Do($"press {node.Role} {node.Name} {modifiers}", () => w.Click(at, MouseButton.Left, modifiers, random.Next(5) == 0 ? 2 : 1));
        }

        void Press(Role role, string name)
        {
            if (All().FirstOrDefault(n => n.Role == role && n.Name == name) is { } node)
            {
                Do($"press {name}", () => w.Click(node));
            }
        }

        void Key(string key) => Do($"key {key}", () => w.Key(key));

        void Type(string text) => Do($"type {text}", () => w.Type(text));

        void Wait(int ms) => Do($"wait {ms}", () => w.Advance(TimeSpan.FromMilliseconds(ms)).Draw());

        void Do(string what, Action act)
        {
            Did.Add(what);
            act();
        }

        IEnumerable<AccessNode> All() => w.Tree.Root.Below().Where(static n => n.Node.IsAlive && n.Node.IsShowing());

        Point Anywhere() => new(random.Next((int)Width), random.Next((int)Height));

        T Any<T>(IReadOnlyList<T> choices) => choices[random.Next(choices.Count)];
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void Whatever_is_done_can_be_undone_and_a_window_closed_at_any_moment_leaves_nothing(int seed) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.Windows;
        Win.UseThemes();
        var random = new Random(seed);
        for (int session = 0; session < 5; session++)
        {
            var book = Seed.Make(Today);
            var began = book.All.OrderBy(static t => t.Id).ToArray();
            var w = new TestWindow(() => new PurserApp(book, Today, static _ => Task.FromResult<string?>(null)).Build());
            w.Window.Keymap = PurserApp.Keys;
            w.Draw();
            var person = new Person(w, random);
            try
            {
                for (int step = random.Next(40, 160); step > 0; step--)
                {
                    person.Act();
                }

                Graph.Current.Validate();
                UiStore.Current.Validate();
                w.Dispose();
                UI.LiveCounts.Nodes.Should().Be(0);
                Reactive.LiveCounts.Nodes.Should().Be(0);
                while (book.History.Undo())
                {
                }

                book.All.OrderBy(static t => t.Id).Should().Equal(began);
            }
            catch (Exception error)
            {
                throw new InvalidOperationException($"Session {session}: {string.Join(" | ", person.Did.TakeLast(15))}", error);
            }
        }
    });
}
