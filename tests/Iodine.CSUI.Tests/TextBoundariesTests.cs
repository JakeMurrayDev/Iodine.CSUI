namespace Iodine.CSUI.Tests;

public class TextBoundariesTests
{
    // "e" + combining acute (2 chars, 1 grapheme), a surrogate pair, a ZWJ family (several pairs, 1 grapheme).
    const string Accent = "é";
    const string Grin = "\U0001F600";
    const string Family = "\U0001F468‍\U0001F469‍\U0001F467";

    [Fact]
    public void Graphemes_step_over_combining_marks_surrogate_pairs_and_joined_emoji()
    {
        string s = "a" + Accent + Grin + Family + "z";
        int[] stops = [0, 1, 3, 5, 5 + Family.Length, s.Length];
        for (int i = 0; i < stops.Length - 1; i++)
        {
            Assert.Equal(stops[i + 1], TextBoundaries.NextGrapheme(s, stops[i]));
            Assert.Equal(stops[i], TextBoundaries.PreviousGrapheme(s, stops[i + 1]));
        }
        Assert.Equal(s.Length, TextBoundaries.NextGrapheme(s, s.Length));
        Assert.Equal(0, TextBoundaries.PreviousGrapheme(s, 0));
        Assert.Equal(1, TextBoundaries.Floor(s, 2));          // inside the accent
        Assert.Equal(3, TextBoundaries.Floor(s, 4));          // between a surrogate pair's halves
        Assert.Equal(5, TextBoundaries.Floor(s, 7));          // inside the family
        Assert.Equal(s.Length, TextBoundaries.Floor(s, 99));
    }

    [Theory]
    [InlineData("hello brave_new world", 21, 16)]
    [InlineData("hello brave_new world", 16, 6)]
    [InlineData("hello brave_new world", 15, 6)]
    [InlineData("hello, world", 7, 0)]       // skips ", " then the word
    [InlineData("  lead", 2, 0)]
    [InlineData("", 0, 0)]
    public void Previous_word_start_skips_separators_then_the_word(string s, int from, int expected) =>
        Assert.Equal(expected, TextBoundaries.PreviousWordStart(s, from));

    [Theory]
    [InlineData("hello brave_new world", 0, 5)]
    [InlineData("hello brave_new world", 5, 15)]
    [InlineData("hello, world", 5, 12)]
    [InlineData("tail  ", 4, 6)]
    [InlineData("", 0, 0)]
    public void Next_word_end_skips_separators_then_the_word(string s, int from, int expected) =>
        Assert.Equal(expected, TextBoundaries.NextWordEnd(s, from));

    [Theory]
    [InlineData("hello brave world", 8, 6, 11)]     // a word
    [InlineData("hello   world", 6, 5, 8)]          // a run of spaces
    [InlineData("a, b", 1, 1, 2)]                   // one punctuation mark
    [InlineData("café au lait", 2, 0, 4)]      // letters beyond ASCII
    [InlineData("hello", 5, 0, 5)]                  // at the end: the word before
    public void A_double_click_selects_the_word_spaces_or_mark_under_it(string s, int at, int start, int end) =>
        Assert.Equal((start, end), TextBoundaries.WordAt(s, at));

    [Fact]
    public void A_double_click_on_an_emoji_selects_the_whole_cluster()
    {
        string s = "hi " + Family + " yo";
        Assert.Equal((3, 3 + Family.Length), TextBoundaries.WordAt(s, 4));
        Assert.Equal((0, 0), TextBoundaries.WordAt("", 0));
    }
}
