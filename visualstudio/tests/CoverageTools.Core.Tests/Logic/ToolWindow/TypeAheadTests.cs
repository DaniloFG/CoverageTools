using CoverageTools.Core.Tests.Support;
using CoverageTools.VisualStudio.Logic.ToolWindow;

namespace CoverageTools.Core.Tests.Logic.ToolWindow;

public class TypeAheadTests
{
    private static readonly string[] Names = ["src", "Cache.cs", "Calculator.cs", "Card.cs", "Program.cs", "summary.py"];

    private readonly ManualClock _clock = new();
    private readonly TypeAhead _typeAhead;
    private int _row = -1;

    public TypeAheadTests() => _typeAhead = new TypeAhead(_clock);

    [Fact]
    public void Letters_typed_one_after_the_other_lead_to_the_name_that_begins_with_them()
    {
        Assert.Equal("Cache.cs", Type("c"));
        Assert.Equal("Cache.cs", Type("a"));
        Assert.Equal("Calculator.cs", Type("l"));
    }

    [Fact]
    public void Case_does_not_matter()
    {
        Assert.Equal("Program.cs", Type("PRO"));
    }

    [Fact]
    public void After_a_pause_another_name_is_searched_for_below_the_row()
    {
        Assert.Equal("Cache.cs", Type("c"));
        _clock.Advance(TypeAhead.Pause);
        Assert.Equal("Calculator.cs", Type("c"));
        _clock.Advance(TypeAhead.Pause);
        Assert.Equal("Program.cs", Type("p"));
    }

    [Fact]
    public void The_same_letter_again_goes_from_one_name_to_the_next_and_back_to_the_top()
    {
        Assert.Equal(["Cache.cs", "Calculator.cs", "Card.cs", "Cache.cs"], Enumerable.Range(0, 4).Select(_ => Type("c")));
    }

    [Fact]
    public void A_name_that_begins_with_a_letter_twice_is_found_by_typing_it_twice()
    {
        string[] names = ["access.cs", "about.cs", "aardvark.cs"];

        Assert.Equal(0, _typeAhead.Find("a", names.Length, i => names[i], -1));
        Assert.Equal(2, _typeAhead.Find("a", names.Length, i => names[i], 0));
    }

    [Fact]
    public void A_letter_that_leads_nowhere_changes_nothing()
    {
        Assert.Equal("Calculator.cs", Type("cal"));
        Assert.Null(Type("x"));
        Assert.Equal("Calculator.cs", Type("c"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("\t")]
    [InlineData("\r")]
    [InlineData("\u001b")]
    [InlineData(" ")]
    public void What_begins_no_name_searches_for_nothing(string text)
    {
        Assert.Null(Type(text));
        Assert.Equal("src", Type("s"));
    }

    [Fact]
    public void A_space_inside_a_name_counts()
    {
        string[] names = ["My Api", "My Web"];

        Assert.Equal(0, _typeAhead.Find("my", 2, i => names[i], -1));
        Assert.Equal(0, _typeAhead.Find(" ", 2, i => names[i], 0));
        Assert.Equal(1, _typeAhead.Find("w", 2, i => names[i], 0));
    }

    [Fact]
    public void An_empty_list_has_nothing_to_find_and_nothing_waits_on_a_timer()
    {
        Assert.Null(_typeAhead.Find("a", 0, _ => throw new InvalidOperationException(), -1));
        Assert.Equal(0, _clock.Waiting);
    }

    private string? Type(string text)
    {
        if (_typeAhead.Find(text, Names.Length, i => Names[i], _row) is not { } row) return null;
        _row = row;
        return Names[row];
    }
}
