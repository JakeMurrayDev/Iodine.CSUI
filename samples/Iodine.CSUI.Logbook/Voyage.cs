using System.Text;

namespace Iodine.CSUI.Logbook;

/// <summary>The log the app opens with: two weeks of a made-up cutter's voyage, and what her crew said about it.</summary>
public static class Voyage
{
    static readonly (string Day, string[] Entries)[] Days =
    [
        ("Cast off", ["Slipped at first light on the ebb with eleven aboard. Wind south-west, three to four, and a grey sky that promised little and kept its word.", "The new mainsail sets well. There is a crease along the second batten that a day's pull should take out.", "Course west by south to clear the banks. Log reads nothing yet, which the mate calls an honest start."]),
        ("The banks", ["Sounded every half hour from four bells. Seven fathoms, then five, then a long stretch of nine over sand and shell.", "A trawler crossed ahead without lights at 03:20. Nobody was hurt, and the cook has new words for it.", "By noon the water had gone from brown to green, and we put the lead away."]),
        ("Open water", ["Wind backed south and freshened to five. One reef at the change of the watch, without fuss.", "Forty-one miles to noon, which is the best day's run so far. The log line was wet through and reads a little short; add a mile for luck and take it off again for honesty.", "Dolphins at dusk, nine or ten of them, under the bow for the better part of an hour."]),
        ("A slow day", ["Becalmed from six until four. The sea went flat, and then it went quiet, and then everyone found something to mend.", "Took the starboard pump apart. The leather is worn through on one side and will not last the month. A spare was on the list and is not in the locker.", "Wrote letters. Swam, in turns, with a line."]),
        ("Weather", ["The glass fell nine points between midnight and breakfast. Two reefs, the small jib, and everything loose put below.", "It came at ten from the north-west, all at once, thirty-five knots with more in the gusts. She lies to it better than any of us do.", "The galley fire went out twice. Bread and cold fish, taken standing up."]),
        ("After it", ["Wind down to four by the forenoon, with a tall swell left over. Shook out the reefs one at a time.", "Damage: one fender lost, a stanchion bent on the port quarter, the chart table damp. The bent stanchion can wait for a vice; until then nobody leans on it.", "Slept, mostly."]),
        ("The islands", ["Raised the light at 02:10, two flashes every ten seconds, bearing north-west by west, as near to where it should be as anyone could ask.", "Stood off until we could see the rocks as well as hear them. Anchored in six fathoms, good holding in mud, at half past seven.", "The harbour master came out in a very small boat and stayed for two breakfasts."]),
        ("Ashore", ["Water, lamp oil, onions, and a leather for the pump, cut from a boot by a man who would take nothing for the boot.", "Half the crew climbed the hill and report that the sea is also on the other side.", "Wind forecast fair for Thursday. We will take it."]),
        ("Homeward", ["Weighed at six with the kettle already on. Wind west, four, and for once behind us.", "She ran eight knots for two hours with nobody touching the wheel more than they had to.", "Passed the place where it was calm. It was not calm."]),
        ("Landfall", ["Saw the church before the land under it. The mate claims the sighting, and so does the boy; the log gives it to the boy.", "Took the flood up the river in the last of the light. Eleven aboard, as when we left, and one fender fewer.", "Alongside at 21:40. Closed the log."]),
    ];

    /// <summary>The log as written.</summary>
    public static string Text { get; }

    /// <summary>Its formats: the headings, and a few words that stand out.</summary>
    public static FormatRun[] Runs { get; }

    /// <summary>What the crew said about it.</summary>
    public static Remark[] Remarks() =>
    [
        On("crease along the second batten", "Mara", "Gone by the third day. Strike this?"),
        On("without lights", "Idris", "Reported it when we were back in range. They say they will talk to him."),
        On("add a mile for luck and take it off again for honesty", "Mara", "The owner reads this, you know."),
        On("worn through on one side", "Idris", "Please put the spare on the list in ink this time."),
        On("thirty-five knots", "Tove", "The glass on the mast says thirty-eight."),
        On("She lies to it better than any of us do", "Mara", "Keep this one."),
        On("the log gives it to the boy", "Tove", "The mate has asked for this to be corrected."),
    ];

    static Remark On(string quote, string by, string words) => new(by, words, quote, Text.IndexOf(quote, StringComparison.Ordinal));

    static Voyage()
    {
        var text = new StringBuilder();
        var runs = new List<FormatRun>();
        foreach (var (day, entries) in Days)
        {
            if (text.Length > 0)
            {
                text.Append('\n');
            }

            runs.Add(new FormatRun(text.Length, day.Length, new TextFormat(Size: LogDocument.HeadingSize)));
            text.Append(day).Append('\n');
            foreach (string entry in entries)
            {
                text.Append(entry).Append('\n');
            }
        }

        Text = text.ToString().TrimEnd('\n');
        foreach (var (words, flags) in new[] { ("Damage:", FormatFlags.Bold), ("two flashes every ten seconds", FormatFlags.Italic), ("Closed the log.", FormatFlags.Italic), ("Course west by south", FormatFlags.Bold) })
        {
            runs.Add(new FormatRun(Text.IndexOf(words, StringComparison.Ordinal), words.Length, new TextFormat(flags)));
        }

        Runs = [.. runs];
    }
}
