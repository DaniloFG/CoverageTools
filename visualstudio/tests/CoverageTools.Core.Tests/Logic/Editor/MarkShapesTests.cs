using CoverageTools.VisualStudio.Logic.Editor;

namespace CoverageTools.Core.Tests.Logic.Editor;

public class MarkShapesTests
{
    public static TheoryData<double, double> Sizes
    {
        get
        {
            var sizes = new TheoryData<double, double>();
            foreach (var zoom in new[] { 0.2, 0.5, 0.8, 1, 1.1, 1.21, 1.5, 2, 4 })
                foreach (var pixels in new[] { 1, 1.25, 1.5, 1.75, 2, 3 })
                    sizes.Add(zoom, pixels);
            return sizes;
        }
    }

    [Fact]
    public void Covered_is_a_full_bar() => Assert.Equal([new Box(1, 15, 7, 44)], MarkShapes.Of(new Stripe(15, 45, LineState.Covered), 1, 1));

    [Fact]
    public void Covered_in_part_is_half_a_bar() =>
        Assert.Equal([new Box(1, 15, 4, 44)], MarkShapes.Of(new Stripe(15, 45, LineState.PartiallyCovered), 1, 1));

    [Fact]
    public void Not_covered_is_an_empty_bar() => Assert.Equal(
        [new Box(1, 15, 3, 44), new Box(5, 15, 7, 44), new Box(3, 15, 5, 17), new Box(3, 42, 5, 44)],
        MarkShapes.Of(new Stripe(15, 45, LineState.NotCovered), 1, 1));

    [Theory]
    [MemberData(nameof(Sizes))]
    public void Edges_are_between_two_pixels_whatever_the_zoom_and_the_screen(double zoom, double pixels)
    {
        foreach (var box in States.SelectMany(state => MarkShapes.Of(new Stripe(-3.3, 41.9, state), zoom, pixels)))
        {
            foreach (var edge in new[] { box.Left, box.Top, box.Right, box.Bottom }) Assert.Equal(Math.Round(edge * pixels), edge * pixels, 6);
            Assert.True(box.Right > box.Left && box.Bottom > box.Top, $"{box} is empty.");
        }
    }

    /// <summary>Any further and it would be seen to begin on another line.</summary>
    [Theory]
    [MemberData(nameof(Sizes))]
    public void It_begins_at_the_pixel_nearest_to_where_its_line_does(double zoom, double pixels)
    {
        foreach (var top in new[] { -3.3, 0, 15.2, 30.7, 60.9 })
        {
            var begins = MarkShapes.Of(new Stripe(top, top + 15, LineState.Covered), zoom, pixels)[0].Top;
            Assert.InRange((begins - (top * zoom)) * pixels, -0.5001, 0.5001);
        }
    }

    [Theory]
    [MemberData(nameof(Sizes))]
    public void The_three_are_told_apart_by_what_is_filled_from_side_to_side(double zoom, double pixels)
    {
        // Below this there are too few pixels for three shapes: the colour is what is left.
        if (zoom * pixels < 0.7) return;

        var (left, right) = (Filled(LineState.Covered)[0], Filled(LineState.Covered)[^1]);
        Assert.Equal(Enumerable.Range(left, right - left + 1), Filled(LineState.Covered));
        var half = Filled(LineState.PartiallyCovered);
        Assert.Equal(Enumerable.Range(left, half.Length), half);
        Assert.InRange((double)half.Length / (right - left + 1), 0.4, 0.67);
        var sides = Filled(LineState.NotCovered);
        Assert.Contains(left, sides);
        Assert.Contains(right, sides);
        Assert.Equal(sides, sides.Select(pixel => left + right - pixel).Order());
        Assert.True(sides.Length < right - left + 1, "It is not empty.");

        // The pixels at half its height.
        int[] Filled(LineState state) => MarkShapes.Of(new Stripe(0, 40, state), zoom, pixels)
            .Where(box => box.Top < 20 * zoom && box.Bottom > 20 * zoom)
            .SelectMany(box => Enumerable.Range((int)Math.Round(box.Left * pixels), (int)Math.Round((box.Right - box.Left) * pixels)))
            .Order()
            .ToArray();
    }

    [Theory]
    [MemberData(nameof(Sizes))]
    public void Stripes_that_follow_each_other_are_one_pixel_apart(double zoom, double pixels)
    {
        var above = MarkShapes.Of(new Stripe(-2.4, 22.6, LineState.Covered), zoom, pixels);
        var below = MarkShapes.Of(new Stripe(22.6, 47.6, LineState.NotCovered), zoom, pixels);
        Assert.Equal(1, (below.Min(box => box.Top) - above.Max(box => box.Bottom)) * pixels, 6);
    }

    [Theory]
    [MemberData(nameof(Sizes))]
    public void It_stays_inside_the_margin(double zoom, double pixels)
    {
        foreach (var box in States.SelectMany(state => MarkShapes.Of(new Stripe(0, 15, state), zoom, pixels)))
        {
            Assert.InRange(box.Left, 0, MarkShapes.MarginWidth * zoom);
            Assert.InRange(box.Right, 0, (MarkShapes.MarginWidth * zoom) + (1 / pixels));
        }
    }

    private static LineState[] States => [LineState.Covered, LineState.PartiallyCovered, LineState.NotCovered];
}
