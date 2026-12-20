using AwesomeAssertions.Execution;

using Iodine.CSUI;
using Iodine.CSUI.Examples;
using Iodine.CSUI.Playground;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The playground's pages and the services board as a screen reader and a Windows or Linux user meet them: every field
/// is named by its caption, and keys are named as the platform names them.
/// </summary>
public class PlaygroundTests
{
    static readonly string[] MacGlyphs = ["⌘", "⌥", "⇧", "⌃"];

    static void EachPage(Action<string, TestWindow> visit) => TestWindow.Run(() =>
    {
        PlaygroundApp app = null!;
        using var w = TestWindow.Attach(h => (app = new PlaygroundApp(h)).Window, new Size(1360, 880), 1f);
        for (int page = 0; ; page++)
        {
            app.Go(page);
            if (page > 0 && app.PageIndex == 0)
            {
                break;
            }

            w.Draw();
            visit(app.PageTitle, w);
        }
    });

    static void OnPage(string title, Action<TestWindow> visit) => TestWindow.Run(() =>
    {
        PlaygroundApp app = null!;
        using var w = TestWindow.Attach(h => (app = new PlaygroundApp(h)).Window, new Size(1360, 3400), 1f);
        app.Go(Array.FindIndex(PlaygroundApp.Pages, p => p.Title == title));
        w.Draw();
        app.PageTitle.Should().Be(title);
        visit(w);
    });

    [Fact]
    public void The_nested_dialog_closes_without_closing_the_editor() => OnPage("Popups", w =>
    {
        var settle = TimeSpan.FromMilliseconds(400);
        w.Click(w.Get(Role.Button, "Edit profile…")).Advance(settle);
        w.Click(w.Get(Role.Button, "Discard…")).Advance(settle);
        w.Get(Role.Dialog, "Discard your changes?");
        w.Click(w.Get(Role.Button, "Keep editing")).Advance(settle);
        w.Get(Role.Dialog, "Edit profile");
        w.Click(w.Get(Role.Button, "Save")).Advance(settle);
        w.Query(Role.Dialog, "Edit profile").Should().BeNull();
        w.Get(Role.Dialog, "Saved");
    });

    [Fact]
    public void Each_choice_keeps_its_label_and_group() => OnPage("Choices", w =>
    {
        w.Click(w.Get(Role.Switch, "Airplane mode"));
        w.Get(Role.Switch, "Wi-Fi").Has(AccessStates.Disabled).Should().BeTrue();
        w.Get(Role.CheckBox, "All apples").Has(AccessStates.Mixed).Should().BeTrue();
        w.Click(w.Get(Role.CheckBox, "All apples"));
        w.Get(Role.CheckBox, "Fuji").Has(AccessStates.Checked).Should().BeTrue();
        w.Get(Role.CheckBox, "I agree to the terms (required)").Has(AccessStates.Checked).Should().BeFalse();
    });

    [Fact]
    public void The_scoped_signup_form_validates_and_resets_its_fields() => OnPage("Forms", w =>
    {
        w.Click(w.Get(Role.Button, "Create account"));
        w.Get(Role.TextField, "Email").Has(AccessStates.Invalid).Should().BeTrue();
        w.Click(w.Get(Role.Button, "Reset"));
        w.Get(Role.TextField, "Email").Has(AccessStates.Invalid).Should().BeFalse();
    });

    [Fact]
    public void The_edit_menu_tracks_zoom_and_opens_its_share_submenu() => OnPage("Menus", w =>
    {
        var settle = TimeSpan.FromMilliseconds(400);
        w.Click(w.Get(Role.Button, "Edit", exact: false)).Advance(settle);
        w.Click(w.Get(Role.MenuItemRadio, "150%"));
        w.Get(Role.MenuItemRadio, "150%").Has(AccessStates.Checked).Should().BeTrue();
        w.Hover(w.Get(Role.MenuItem, "Share", exact: false)).Advance(settle);
        w.Get(Role.MenuItem, "Copy link");
    });

    static IEnumerable<string> GlyphLines(string snapshot) =>
        snapshot.Split('\n').Where(l => MacGlyphs.Any(g => l.Contains(g, StringComparison.Ordinal))).Select(l => l.Trim());

    [Fact]
    public void Every_page_has_room_for_text_as_large_as_a_person_can_ask_for()
    {
        using var every = new AssertionScope();
        EachPage(static (page, w) => w.ShouldFitLargeText(page));
    }

    [Fact]
    public void Every_field_on_every_page_is_named_for_a_screen_reader()
    {
        var unnamed = new List<string>();
        EachPage((page, w) =>
        {
            if (page == "Mac")
            {
                return;
            }

            foreach (var field in w.QueryAll(Role.TextField).Concat(w.QueryAll(Role.TextArea)))
            {
                if (string.IsNullOrWhiteSpace(field.Name))
                {
                    unnamed.Add($"{page}: a {field.Role} holding '{field.Value}'");
                }
            }
        });
        string.Join("\n", unnamed).Should().BeEmpty("a screen reader reads a field by its name, and these would be read as just 'edit'");
    }

    [Fact]
    public void A_chosen_accent_brings_a_label_that_reads_on_it_and_without_one_the_themes_are_the_frameworks() => TestWindow.Run(() =>
    {
        PlaygroundApp app = null!;
        using var w = TestWindow.Attach(h => (app = new PlaygroundApp(h)).Window, new Size(1360, 880), 1f);
        w.Draw();
        (Themes.LightTheme, Themes.DarkTheme).Should().Be((Theme.Light, Theme.Dark));

        foreach (var accent in Kit.Palette)
        {
            app.Accent.Value = accent;
            w.Draw();
            foreach (var theme in new[] { Themes.LightTheme, Themes.DarkTheme })
            {
                foreach (var shade in new[] { theme.Accent, theme.AccentHover, theme.AccentPressed })
                {
                    ThemeDefaultsTests.Contrast(theme.TextOnAccent, shade).Should().BeGreaterThanOrEqualTo(4.5, "a button's label is on {0}", shade);
                }
            }
        }

        app.Accent.Value = Theme.Light.Accent;
        w.Draw();
        Themes.DarkTheme.Should().Be(Theme.Dark);
    });

    [Fact]
    public void The_page_search_takes_typing_as_its_key_opens_it_and_goes_to_the_page() => TestWindow.Run(() =>
    {
        PlaygroundApp app = null!;
        using var w = TestWindow.Attach(h => (app = new PlaygroundApp(h)).Window, new Size(1360, 880), 1f);
        w.Draw();
        foreach (string page in new[] { "Pickers", "Native shell" })
        {
            w.Key("secondary-k").Advance(TimeSpan.FromMilliseconds(500));
            w.Type(page).Key(Key.Enter).Advance(TimeSpan.FromMilliseconds(500));
            app.PageTitle.Should().Be(page);
        }
    });

    [Fact]
    public void Off_macOS_the_pages_and_the_board_name_keys_as_the_platform_does()
    {
        if (OperatingSystem.IsMacOS())
        {
            throw Xunit.Sdk.SkipException.ForSkip("macOS names keys by these glyphs");
        }

        var found = new List<string>();
        EachPage((page, w) =>
        {
            if (page != "Mac")
            {
                found.AddRange(GlyphLines(w.Snapshot()).Select(l => page + ": " + l));
            }
        });
        TestWindow.Run(() =>
        {
            using var w = TestWindow.Attach(h => new SignalsServicesApp(h).Window);
            w.Draw();
            found.AddRange(GlyphLines(w.Snapshot()).Select(l => "the services board: " + l));
        });
        string.Join("\n", found).Should().BeEmpty("⌘, ⌥, ⇧ and ⌃ are Mac keys; elsewhere a shortcut reads as Ctrl+K");
    }
}
