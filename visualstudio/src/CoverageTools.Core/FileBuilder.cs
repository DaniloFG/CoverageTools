namespace CoverageTools.Core;

/// <summary>
/// Collects the records of one file, in any order. The numbers are what a report says, so any is taken: a place that is negative or not
/// finite is 0, a count that is negative or not a number is 0, fractions are cut off and what is too large is the largest value.
/// </summary>
/// <remarks>One thread at a time.</remarks>
public sealed class FileBuilder(string path)
{
    private readonly List<StatementRecord> _statements = [];
    private readonly List<BranchRecord> _branches = [];
    private readonly List<DeclarationRecord> _declarations = [];

    /// <summary>A whole line.</summary>
    public void AddLine(double line, double count) => _statements.Add(new StatementRecord(ToPlace(line), 0, 0, 0, ToCount(count)));

    public void AddStatement(double startLine, double startColumn, double endLine, double endColumn, double count) =>
        _statements.Add(new StatementRecord(ToPlace(startLine), ToPlace(startColumn), ToPlace(endLine), ToPlace(endColumn), ToCount(count)));

    public void AddBranch(double line, double column, double arm, double count) =>
        _branches.Add(new BranchRecord(ToPlace(line), ToPlace(column), ToPlace(arm), ToCount(count)));

    public void AddDeclaration(string name, double startLine, double startColumn, double endLine, double endColumn, double count) =>
        _declarations.Add(new DeclarationRecord(
            name, ToPlace(startLine), ToPlace(startColumn), ToPlace(endLine), ToPlace(endColumn), ToCount(count)));

    /// <summary>The file so far, every kind of record sorted by its key.</summary>
    public FileCoverage Build() => new(path, Sorted(_statements), Sorted(_branches), Sorted(_declarations));

    private static uint ToCount(double value) => !(value > 0) ? 0 : value >= CoverageCounts.Max ? CoverageCounts.Max : (uint)value;

    private static uint ToPlace(double value) =>
        double.IsNaN(value) || double.IsInfinity(value) || value < 0 ? 0 : value >= uint.MaxValue ? uint.MaxValue : (uint)value;

    /// <summary>Records with equal keys keep the order they came in.</summary>
    private static T[] Sorted<T>(List<T> records)
        where T : struct, ICountedRecord<T>
    {
        var given = records.ToArray();
        var last = 1;
        while (last < given.Length && given[last - 1].CompareKeyTo(given[last]) <= 0) last++;
        if (last >= given.Length) return given;

        var order = new int[given.Length];
        for (var i = 0; i < order.Length; i++) order[i] = i;
        Array.Sort(order, (x, y) =>
        {
            var byKey = given[x].CompareKeyTo(given[y]);
            return byKey != 0 ? byKey : x.CompareTo(y);
        });
        return Array.ConvertAll(order, i => given[i]);
    }
}
