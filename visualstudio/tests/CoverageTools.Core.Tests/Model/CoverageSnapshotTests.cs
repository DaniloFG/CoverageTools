namespace CoverageTools.Core.Tests.Model;

public class CoverageSnapshotTests
{
    [Fact]
    public void Without_files_there_is_no_coverage()
    {
        Assert.True(CoverageSnapshot.Empty.IsEmpty);
        Assert.Equal(0, CoverageSnapshot.Empty.Version);
        Assert.Equal(default, CoverageSnapshot.Empty.Summary);
        Assert.Null(CoverageSnapshot.Empty.Find("/w/a.cs"));
    }

    [Fact]
    public void Totals_count_a_file_of_two_projects_once()
    {
        var shared = new CoveredFile([Lines("/w/a.cs", 1, 0), Lines("/w/a.cs", 0, 0)], PathRules.Posix);
        var snapshot = new CoverageSnapshot(3, [shared, new([Lines("/w/b.cs", 0)], PathRules.Posix)], [], PathRules.Posix);

        Assert.False(snapshot.IsEmpty);
        Assert.Equal(3, snapshot.Version);
        Assert.Equal(new CoverageCount(1, 3), snapshot.Summary.Statements);
        Assert.Equal(new CoverageCount(1, 2), snapshot.Find("/w/a.cs")!.Summary.Statements);
        Assert.Equal([1u, 0u], shared.Union().Statements.Select(statement => statement.Count));
    }

    [Fact]
    public void Finds_a_file_as_the_platform_compares_paths()
    {
        static CoverageSnapshot Of(string path, PathRules rules) => new(1, [new([Lines(path, 1)], rules)], [], rules);

        Assert.NotNull(Of(@"C:\w\A.cs", PathRules.Windows).Find(@"c:\W\a.cs"));
        Assert.Null(Of("/w/A.cs", PathRules.Posix).Find("/w/a.cs"));
    }

    /// <summary>A file with these counts, one line each.</summary>
    private static FileCoverage Lines(string path, params int[] counts)
    {
        var builder = new FileBuilder(path);
        for (var i = 0; i < counts.Length; i++) builder.AddLine(i + 1, counts[i]);
        return builder.Build();
    }
}
