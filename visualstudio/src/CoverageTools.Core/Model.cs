namespace CoverageTools.Core;

/// <summary>How many of something were covered.</summary>
public readonly record struct CoverageCount(int Covered, int Total)
{
    public static CoverageCount operator +(CoverageCount a, CoverageCount b) => new(a.Covered + b.Covered, a.Total + b.Total);
}

public readonly record struct FileSummary(CoverageCount Statements, CoverageCount Branches, CoverageCount Declarations)
{
    public static FileSummary operator +(FileSummary a, FileSummary b) =>
        new(a.Statements + b.Statements, a.Branches + b.Branches, a.Declarations + b.Declarations);
}

/// <summary>
/// Lines count from 1 and columns from 0. A record at line 0 is one the report counts without saying where it is. An end line of 0 stands
/// for the whole start line, and an end column of <see cref="CoverageCounts.EndOfLine"/> for the end of its line.
/// </summary>
public readonly record struct StatementRecord(uint StartLine, uint StartColumn, uint EndLine, uint EndColumn, uint Count)
    : ICountedRecord<StatementRecord>
{
    int ICountedRecord<StatementRecord>.CompareKeyTo(in StatementRecord other)
    {
        if (StartLine != other.StartLine) return StartLine < other.StartLine ? -1 : 1;
        if (StartColumn != other.StartColumn) return StartColumn < other.StartColumn ? -1 : 1;
        if (EndLine != other.EndLine) return EndLine < other.EndLine ? -1 : 1;
        return EndColumn.CompareTo(other.EndColumn);
    }

    StatementRecord ICountedRecord<StatementRecord>.WithCount(uint count) => this with { Count = count };
}

/// <summary>One way a branch can go. The arms of a branch share its line and column.</summary>
public readonly record struct BranchRecord(uint Line, uint Column, uint Arm, uint Count) : ICountedRecord<BranchRecord>
{
    int ICountedRecord<BranchRecord>.CompareKeyTo(in BranchRecord other)
    {
        if (Line != other.Line) return Line < other.Line ? -1 : 1;
        if (Column != other.Column) return Column < other.Column ? -1 : 1;
        return Arm.CompareTo(other.Arm);
    }

    BranchRecord ICountedRecord<BranchRecord>.WithCount(uint count) => this with { Count = count };
}

/// <summary>A function or a method.</summary>
public readonly record struct DeclarationRecord(string Name, uint StartLine, uint StartColumn, uint EndLine, uint EndColumn, uint Count)
    : ICountedRecord<DeclarationRecord>
{
    /// <summary>By name and start line only: the columns and the end differ between tools.</summary>
    int ICountedRecord<DeclarationRecord>.CompareKeyTo(in DeclarationRecord other)
    {
        var byName = string.CompareOrdinal(Name, other.Name);
        return byName != 0 ? byName : StartLine.CompareTo(other.StartLine);
    }

    DeclarationRecord ICountedRecord<DeclarationRecord>.WithCount(uint count) => this with { Count = count };
}

public static class CoverageCounts
{
    /// <summary>"Up to the end of the line" in an end column.</summary>
    public const uint EndOfLine = uint.MaxValue;

    /// <summary>The largest count a record holds: sums stop here instead of wrapping.</summary>
    public const uint Max = uint.MaxValue;

    public static uint Add(uint a, uint b)
    {
        var sum = unchecked(a + b);
        return sum < a ? Max : sum;
    }
}

/// <summary>
/// The coverage of one file. Immutable; any thread. Each kind of record is sorted by its key; those with equal keys are all kept, in the
/// order the report has them: the tools count them one by one (several lambdas on one line, a line of several methods), and the totals
/// have to be the tools' own.
/// </summary>
public sealed class FileCoverage
{
    private readonly StatementRecord[] _statements;
    private readonly BranchRecord[] _branches;
    private readonly DeclarationRecord[] _declarations;

    /// <summary>Takes the arrays as they are: sorted, and never changed again.</summary>
    internal FileCoverage(string path, StatementRecord[] statements, BranchRecord[] branches, DeclarationRecord[] declarations)
    {
        Path = path;
        _statements = statements;
        _branches = branches;
        _declarations = declarations;
        Summary = new FileSummary(Count(statements), Count(branches), Count(declarations));
    }

    public string Path { get; }

    public IReadOnlyList<StatementRecord> Statements => _statements;

    public IReadOnlyList<BranchRecord> Branches => _branches;

    public IReadOnlyList<DeclarationRecord> Declarations => _declarations;

    public FileSummary Summary { get; }

    /// <summary>The records themselves, for loops where an interface call for each one is felt. Never to be changed.</summary>
    internal StatementRecord[] StatementArray => _statements;

    internal BranchRecord[] BranchArray => _branches;

    internal DeclarationRecord[] DeclarationArray => _declarations;

    private static CoverageCount Count<T>(T[] records)
        where T : struct, ICountedRecord<T>
    {
        var covered = 0;
        foreach (var record in records)
            if (record.Count > 0) covered++;
        return new CoverageCount(covered, records.Length);
    }
}

/// <summary>What sorting and merging need of a record.</summary>
internal interface ICountedRecord<T>
    where T : struct
{
    uint Count { get; }

    int CompareKeyTo(in T other);

    T WithCount(uint count);
}
