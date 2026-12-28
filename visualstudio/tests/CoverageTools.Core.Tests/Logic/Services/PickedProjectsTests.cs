using System.Text;
using CoverageTools.VisualStudio.Logic.Services;

namespace CoverageTools.Core.Tests.Logic.Services;

public class PickedProjectsTests
{
    private const string Solution = "/w/App.sln";

    [Fact]
    public void Remembers_the_last_choice_for_its_place_only()
    {
        var picked = new PickedProjects();
        Assert.Empty(picked.Of(Solution));

        picked.Remember(Solution, ["project:/w/a", "project:/w/b"]);
        picked.Remember(Solution, ["project:/w/b"]);

        Assert.Equal(["project:/w/b"], picked.Of(Solution));
        Assert.Empty(picked.Of("/other/App.sln"));
    }

    [Fact]
    public void Compares_places_as_the_file_system_does()
    {
        var picked = new PickedProjects();
        picked.Remember("/w/App.sln", ["project:/w/a"]);

        Assert.Equal(PathRules.Current.AreSame("/w/App.sln", "/W/APP.SLN") ? 1 : 0, picked.Of("/W/APP.SLN").Count);
    }

    [Fact]
    public void Comes_back_from_what_it_wrote()
    {
        var picked = new PickedProjects();
        picked.Remember("/w/São Paulo/App.sln", ["project:/w/São Paulo/a", "project:/w/b"]);
        using var stream = new MemoryStream();

        picked.Save(stream, "/w/São Paulo/App.sln");
        stream.Position = 0;
        var again = new PickedProjects();
        again.Load(stream);

        Assert.Equal(["project:/w/São Paulo/a", "project:/w/b"], again.Of("/w/São Paulo/App.sln"));
    }

    [Fact]
    public void Writes_nothing_when_there_is_nothing_to_remember_of_what_is_open()
    {
        using var stream = new MemoryStream();

        var picked = new PickedProjects();
        picked.Save(stream, Solution);
        Assert.Equal(0, stream.Length);

        // The state of a solution does not tell of another one.
        picked.Remember("/other/Other.sln", ["project:/other/a"]);
        picked.Save(stream, Solution);
        picked.Save(stream, null);
        Assert.Equal(0, stream.Length);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\n")]
    [InlineData("/w/App.sln")]
    [InlineData("\0\u0001\u0002")]
    public void What_it_did_not_write_is_nothing_to_remember(string text)
    {
        var picked = new PickedProjects();
        picked.Remember(Solution, ["project:/w/a"]);

        picked.Load(new MemoryStream(Encoding.UTF8.GetBytes(text)));

        Assert.Empty(picked.Of(Solution));
    }

    [Fact]
    public void A_stream_that_fails_is_for_the_package_to_tell()
    {
        var picked = new PickedProjects();
        picked.Remember(Solution, ["project:/w/a"]);

        Assert.Throws<IOException>(() => picked.Save(new BrokenStream(), Solution));
        Assert.Single(picked.Of(Solution));

        Assert.Throws<IOException>(() => picked.Load(new BrokenStream()));
        Assert.Empty(picked.Of(Solution));
    }

    [Fact]
    public void Leaves_the_stream_open_for_Visual_Studio()
    {
        var picked = new PickedProjects();
        picked.Remember(Solution, ["project:/w/a"]);
        using var stream = new MemoryStream();

        picked.Save(stream, Solution);
        stream.Position = 0;
        picked.Load(stream);

        Assert.True(stream.CanRead);
    }

    private sealed class BrokenStream : MemoryStream
    {
        public override int Read(byte[] buffer, int offset, int count) => throw new IOException("Broken.");

        public override int Read(Span<byte> buffer) => throw new IOException("Broken.");

        public override void Write(byte[] buffer, int offset, int count) => throw new IOException("Broken.");

        public override void Write(ReadOnlySpan<byte> buffer) => throw new IOException("Broken.");
    }
}
