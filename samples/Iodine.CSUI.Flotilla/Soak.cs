using System.Diagnostics;
using System.Globalization;

using Iodine.CSUI.Rendering;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Flotilla;

/// <summary>
/// The app used offscreen while the server storms at thirty times the rate, checking that nothing grows: <c>--soak MINUTES</c>,
/// so an hour's worth of events takes two minutes. Each round goes to another channel, scrolls up through it and back, and
/// writes a message; some join a call and leave it.
/// </summary>
static class Soak
{
    const int Rate = 1_000, Faster = 30, Samples = 12;
    const double Megabyte = 1e6;

    record struct Sample(double Minutes, int Rounds, long Events, double Objects, double Resident, int Nodes, int Graph);

    /// <returns>0 if memory and the counts of live nodes stayed where they were.</returns>
    public static int Run(TimeSpan worth, int seed)
    {
        using var gpu = GpuContext.CreateHeadless();
        using var app = new Offscreen(gpu, TextSystem.CreateDefault(), Offscreen.Window, seed);
        app.Until("the server's welcome", () => Untrack(() => app.Fleet.Open) is not null);
        app.Fleet.Link.Storm(Rate * Faster);
        var random = new Random(seed);
        int round = 0;
        // until everything that is kept up to a number is there as often as it gets
        for (; round < 60; round++)
        {
            Round(app, random, round);
        }

        long all = (long)(worth.TotalSeconds * Rate), from = app.Fleet.Meter.Said;
        var clock = Stopwatch.StartNew();
        var samples = new List<Sample> { Take(app, clock, round, 0) };
        while (samples.Count <= Samples)
        {
            Round(app, random, round++);
            long said = app.Fleet.Meter.Said - from;
            if (said >= all * samples.Count / Samples)
            {
                samples.Add(Take(app, clock, round, said));
            }
        }

        Console.WriteLine("| minutes | rounds | events | MB of objects without the pictures | MB as the system counts it | UI nodes | graph nodes |");
        Console.WriteLine("|---:|---:|---:|---:|---:|---:|---:|");
        foreach (var x in samples)
        {
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"| {x.Minutes:N1} | {x.Rounds:N0} | {x.Events:N0} | {x.Objects:N1} | {x.Resident:N0} | {x.Nodes:N0} | {x.Graph:N0} |"));
        }

        // how much is kept goes up and down with where in its round a list of pages or pictures is, so thirds are compared
        var (first, last) = (samples[..(Samples / 3)], samples[^(Samples / 3)..]);
        double objects = last.Average(static x => x.Objects) - first.Average(static x => x.Objects);
        double resident = last.Average(static x => x.Resident) - first.Average(static x => x.Resident);
        bool flat = objects < 2 && resident < 32 && last.Max(static x => x.Nodes) <= first.Max(static x => x.Nodes) * 1.1 && last.Max(static x => x.Graph) <= first.Max(static x => x.Graph) * 1.1;
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"soak: {samples[^1].Events:N0} events in {clock.Elapsed.TotalMinutes:N1} min, the last third against the first: objects {objects:+0.0;-0.0;0} MB, all memory {resident:+0;-0;0} MB: {(flat ? "flat" : "GREW")}"));
        return flat ? 0 : 1;
    }

    static void Round(Offscreen app, Random random, int round)
    {
        var fleet = app.Fleet;
        int channel;
        do
        {
            channel = random.Next(fleet.Communities.Count) * 20 + random.Next(18);
        }
        while (fleet.ChannelOf(channel).Shape.Voice);

        app.Go(channel);
        for (int i = 0; i < 40; i++)
        {
            Node view = app.Shell.Talk.List;
            app.Page.Dispatch(new ScrollWheelEvent(new Point(view.WindowPosition.X + 200, view.WindowPosition.Y + 200), new Point(0, i < 25 ? 120 : -200), Precise: true));
            app.Step();
        }

        fleet.Say("Round " + round.ToString(CultureInfo.InvariantCulture));
        if (round % 6 == 0)
        {
            var call = fleet.ChannelOf(channel).Community.Channels.First(static c => c.Shape.Voice);
            app.Shell.Side.Toggle(call);
            app.For(TimeSpan.FromMilliseconds(200));
            app.Shell.Side.Toggle(call);
        }

        app.Step();
    }

    static Sample Take(Offscreen app, Stopwatch clock, int rounds, long events)
    {
        // the same place each time, as communities have more people or fewer
        foreach (int channel in new[] { 40, 60, 80, 0 })
        {
            app.Go(channel);
            app.Until("everybody in it", () => app.Fleet.ChannelOf(channel).Community.People!.IsWhole);
        }

        app.For(TimeSpan.FromMilliseconds(300));
        TrimExcess();
        Reactive.TrimExcess();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
        app.Step();
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
        // what is free inside the heap is used again, and comes and goes with where a collection happens to find things
        var heap = GC.GetGCMemoryInfo(GCKind.FullBlocking);
        return new Sample(clock.Elapsed.TotalMinutes, rounds, events, (heap.HeapSizeBytes - heap.FragmentedBytes - app.Fleet.Pictures.Bytes) / Megabyte,
            Measure.Footprint / Megabyte, LiveCounts.Nodes, Reactive.LiveCounts.Nodes);
    }
}
