using System.Reflection;

using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Every control of the iPhone skin where the tree reads from right to left: drawn as the mirror image of itself, as UIKit's are.</summary>
public partial class IosMirrorTests
{
    static readonly Size Size = new(600, 500);

    /// <summary>A control, or several, with what is done to it before it is looked at.</summary>
    sealed record Case(string Covers, Func<Node> Build, Action<TestWindow>? Then = null);

    static SvgDocument Icon() => SvgDocument.Parse("<svg viewBox='0 0 16 16'><path d='M3 8 L13 8' stroke='currentColor'/></svg>");

    static readonly Case[] All = [.. Controls, .. Screens];

    static Case[] Controls =>
    [
        new($"{nameof(Ios.Label)} {nameof(Ios.Font)}", static () => Ios.Font(Div().FlexCol(), IosTextStyle.Title1).Child(Ios.Label("Settings", IosTextStyle.Title2))),
        new(nameof(Ios.Button), static () => Div().FlexRow().Gap(8).Children(Ios.Button("Save", IosButtonStyle.Filled), Ios.Button("Add", IosButtonStyle.Glass, icon: Icon()), Ios.Button("Cancel"))),
    ];

    public static TheoryData<int, string> Cases()
    {
        var data = new TheoryData<int, string>();
        for (int i = 0; i < All.Length; i++)
        {
            data.Add(i, All[i].Covers);
        }

        return data;
    }

    static TestWindow Window(Func<Node> build, TextDirection direction, out Node root)
    {
        Node made = default;
        var window = new TestWindow(() => made = Provide(ReadingDirection, direction, () =>
            Ios.Root(Div().SizeFull().FlexCol().ItemsStart().Px(60).Py(40).Child(build()))), Size);
        root = made;
        return window;
    }

    static void Compare(LayoutTree tree, Node left, Node right, string path)
    {
        left.Style.Hidden.Should().Be(right.Style.Hidden, path);
        if (left.Style.Hidden)
        {
            return;
        }

        Bounds l = left.WindowBounds().Box, r = right.WindowBounds().Box;
        (r.X, r.Y, r.Width, r.Height).Should().Be((Size.Width - l.Right, l.Y, l.Width, l.Height).Near(r), path);
        if (tree.IsRightToLeft(left.Id) == tree.IsRightToLeft(right.Id))
        {
            return;
        }

        int a = tree.FirstChild(left.Id), b = tree.FirstChild(right.Id);
        for (int i = 0; a != 0 || b != 0; i++)
        {
            (a != 0, b != 0).Should().Be((true, true), $"{path} has the same parts");
            Compare(tree, left.Store.NodeOf(a), right.Store.NodeOf(b), $"{path}/{i}");
            (a, b) = (tree.NextSibling(a), tree.NextSibling(b));
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Each_control_is_the_mirror_image_of_itself(int index, string covers) => TestWindow.Run(() =>
    {
        var one = All[index];
        one.Covers.Should().Be(covers);
        using var left = Window(one.Build, TextDirection.LeftToRight, out var leftRoot);
        using var right = Window(one.Build, TextDirection.RightToLeft, out var rightRoot);
        foreach (var w in new[] { left, right })
        {
            w.Draw();
            one.Then?.Invoke(w);
            w.Advance(TimeSpan.FromSeconds(1));
        }

        Compare(leftRoot.Store.Tree, leftRoot, rightRoot, covers);
    });

    [Fact]
    public void Every_control_has_a_case_here() =>
        typeof(Ios).GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(static m => m.ReturnType == typeof(Node) && m.Name != nameof(Ios.Root)).Select(static m => m.Name).Distinct()
            .Except(All.SelectMany(static c => c.Covers.Split(' '))).Should().BeEmpty();
}

file static class Close
{
    /// <summary>The expected box, or the one found where they differ by less than a fiftieth of a pixel, so that a failure prints both.</summary>
    public static (float, float, float, float) Near(this (float X, float Y, float Width, float Height) want, Bounds found) =>
        MathF.Abs(want.X - found.X) < 0.02f && MathF.Abs(want.Y - found.Y) < 0.02f && MathF.Abs(want.Width - found.Width) < 0.02f && MathF.Abs(want.Height - found.Height) < 0.02f
            ? (found.X, found.Y, found.Width, found.Height) : want;
}
