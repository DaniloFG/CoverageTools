using System.Diagnostics;
using System.Text;
using CoverageTools.Core.Adapters;
using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.Projects;

public sealed class DiskReaderTests : IDisposable
{
    private readonly string _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"ct disk ç {Guid.NewGuid():N}")).FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void An_excluded_folder_is_not_entered()
    {
        Write("src/a.test.js", "node_modules/lib/b.test.js", "src/node_modules/c/d.test.js", "src/keep/e.test.js");
        var entered = new List<string>();
        var reader = new DiskReader { FolderRead = entered.Add };

        var found = reader.Find(_root, ["**/*.test.js"], ["**/node_modules/**"]);

        Assert.Equal([At("src/a.test.js"), At("src/keep/e.test.js")], found);
        Assert.Equal([_root, At("src"), At("src/keep")], entered.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Finds_what_a_search_in_memory_finds()
    {
        string[] files =
        [
            "a.cs", "B.cs", "_c.cs", "a/b.cs", "a-b/c.cs", "a b/c.cs", "a/bin/d.cs", "a/bin/e/f.cs", "a/binary/g.cs", "bin", "obj/h.cs", "x/obj/i.cs",
            "x/y/z/ação.cs", "x/y/z/page.razor.cs", "x/[id]/{n}.cs", "x/.git/j.cs", ".vs/k.cs", "x/y/l.CS", "x/y/m.ts", "x/y/z/w/gen/n.g.cs", "x/gen",
        ];
        Write(files);
        var memory = new MemoryReader(PathRules.Current, _root);
        foreach (var file in files) memory.Write(file, "");
        string[][] includes = [["**/*.cs"], ["*.cs"], ["**/*"], ["**"], ["a/**"], ["**/*.{cs,ts}", "**/bin"], ["x/*/*.cs"], ["**/y/**/*.cs"], ["nothing"], []];
        string[][] excludes =
        [
            [], ["**/bin/**"], ["**/bin/**", "**/obj/**"], ["a/**"], ["/**"], ["**/gen/*"], ["**/bin"], ["**/{bin,obj}/**"], ["{a,x}/**"], ["**/*.g.cs"],
            ["x/y/**"], ["**/y/**/w/**"], ["**/*/**"], ["**"],
        ];

        foreach (var directory in new[] { ".", "a", "x", "x/y/", "bin", "missing" })
            foreach (var include in includes)
                foreach (var exclude in excludes)
                    Assert.Equal(memory.Find(memory.At(directory), include, exclude), new DiskReader().Find(memory.At(directory), include, exclude));
    }

    [Fact]
    public void A_folder_may_be_given_with_a_separator_at_its_end_or_in_a_longer_way()
    {
        Write("a/b.cs");

        foreach (var directory in new[] { At("a") + Path.DirectorySeparatorChar, Path.Combine(At("a"), "..", "a") })
            Assert.Equal([At("a/b.cs")], new DiskReader().Find(directory, ["**/*.cs"], []));
    }

    [UnixFact]
    public void Links_to_folders_are_not_entered_and_those_to_files_are_found()
    {
        Write("a/b/c.cs", "other/d.cs");
        Directory.CreateSymbolicLink(At("a/up"), _root);
        Directory.CreateSymbolicLink(At("a/b/itself"), At("a/b"));
        Directory.CreateSymbolicLink(At("a/other"), At("other"));
        Directory.CreateSymbolicLink(At("a/nowhere"), At("missing"));
        File.CreateSymbolicLink(At("a/link.cs"), At("other/d.cs"));

        Assert.Equal([At("a/b/c.cs"), At("a/link.cs"), At("other/d.cs")], new DiskReader().Find(_root, ["**/*.cs"], []));
        // Only what is below it is not entered: the folder that is searched may be a link.
        Assert.Equal([At("a/other/d.cs")], new DiskReader().Find(At("a/other"), ["**/*.cs"], []));
    }

    [WindowsFact]
    public void Junctions_are_not_entered()
    {
        Write("a/b/c.cs");
        using (var mklink = Process.Start(new ProcessStartInfo("cmd.exe", $"/d /c mklink /J \"{At("a/up")}\" \"{_root}\"") { CreateNoWindow = true })!)
            mklink.WaitForExit();
        Assert.True(Directory.Exists(At("a/up/a/b")));

        Assert.Equal([At("a/b/c.cs")], new DiskReader().Find(_root, ["**/*.cs"], []));
        Assert.Equal([At("a/up/a/b/c.cs")], new DiskReader().Find(At("a/up"), ["**/*.cs"], []));
        // Deleting the folder with it in place would delete what it leads to.
        Directory.Delete(At("a/up"));
    }

    [Fact]
    public void Nothing_is_found_where_no_folder_is()
    {
        Write("a.cs");

        foreach (var directory in new[] { "missing", "a.cs", "a\0b" })
            Assert.Empty(new DiskReader().Find(At(directory), ["**/*"], []));
    }

    [Fact]
    public void A_search_stops_when_it_is_cancelled()
    {
        Write("a/b/c.cs");
        using var before = new CancellationTokenSource();
        before.Cancel();
        Assert.Throws<OperationCanceledException>(() => new DiskReader().Find(_root, ["**/*.cs"], [], before.Token));

        using var during = new CancellationTokenSource();
        var entered = 0;
        var reader = new DiskReader { FolderRead = _ => { if (++entered == 2) during.Cancel(); } };
        Assert.Throws<OperationCanceledException>(() => reader.Find(_root, ["**/*.cs"], [], during.Token));
        Assert.Equal(2, entered);
    }

    [Fact]
    public void A_search_that_is_cancelled_does_not_go_through_the_rest_of_the_folder_it_is_in()
    {
        for (var i = 0; i < 3; i++) Write($"{i}.cs");
        using var cancellation = new CancellationTokenSource();
        var reader = new DiskReader { FolderRead = _ => cancellation.Cancel() };

        Assert.Throws<OperationCanceledException>(() => reader.Find(_root, ["*.cs"], [], cancellation.Token));
    }

    [Fact]
    public void A_text_is_read_without_its_byte_order_mark()
    {
        const string Text = "namespace Ação;\r\n";
        foreach (var encoding in new Encoding[] { new UTF8Encoding(false), new UTF8Encoding(true), Encoding.Unicode, Encoding.BigEndianUnicode })
        {
            File.WriteAllText(At("a.cs"), Text, encoding);
            Assert.Equal(Text, new DiskReader().ReadText(At("a.cs")));
        }
        File.WriteAllBytes(At("a.cs"), []);
        Assert.Equal("", new DiskReader().ReadText(At("a.cs")));
        File.WriteAllBytes(At("a.cs"), [(byte)'a', 0xE7, (byte)'b']);
        Assert.Equal("a\uFFFDb", new DiskReader().ReadText(At("a.cs")));
    }

    [Fact]
    public void A_file_that_another_program_has_open_is_read_when_that_one_lets_it()
    {
        Write("a.cs");
        using (File.Open(At("a.cs"), FileMode.Open, FileAccess.Write, FileShare.Read)) Assert.Equal("", new DiskReader().ReadText(At("a.cs")));
        using (File.Open(At("a.cs"), FileMode.Open, FileAccess.Write, FileShare.None)) Assert.Null(new DiskReader().ReadText(At("a.cs")));
    }

    [Fact]
    public void What_is_not_there_reads_as_absent()
    {
        Write("folder/a.cs");
        var reader = new DiskReader();

        Assert.Equal(PathRules.Current, reader.Rules);
        Assert.Equal(PathKind.File, reader.KindOf(At("folder/a.cs")));
        Assert.Equal(PathKind.Directory, reader.KindOf(At("folder")));
        Assert.Equal(PathKind.Directory, reader.KindOf(At("folder") + Path.DirectorySeparatorChar));
        foreach (var missing in new[] { "folder/b.cs", "missing/a.cs", "folder/a.cs/b", "a\0b", new string('x', 5000) })
        {
            Assert.Equal(PathKind.Missing, reader.KindOf(At(missing)));
            Assert.Null(reader.ReadText(At(missing)));
            Assert.Null(reader.LastWriteTimeUtc(At(missing)));
        }
        Assert.Null(reader.ReadText(At("folder")));
        Assert.Null(reader.LastWriteTimeUtc(At("folder")));
    }

    [Fact]
    public void A_file_that_would_fill_the_memory_reads_as_absent()
    {
        Write("a.cs");
        // The disk keeps nothing of what is not written.
        using (var file = File.OpenWrite(At("a.cs"))) file.SetLength(DiskReader.MaxTextLength + 1L);

        Assert.Null(new DiskReader().ReadText(At("a.cs")));
        Assert.Equal(PathKind.File, new DiskReader().KindOf(At("a.cs")));
    }

    [Fact]
    public void Tells_when_a_file_was_written()
    {
        Write("a.cs");
        var written = new DateTime(2026, 2, 3, 4, 5, 6, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(At("a.cs"), written);

        Assert.Equal(written, new DiskReader().LastWriteTimeUtc(At("a.cs")));
    }

    private string At(string relative) => Path.Combine([_root, .. relative.Split('/')]);

    private void Write(params string[] files)
    {
        foreach (var file in files)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(At(file))!);
            File.WriteAllText(At(file), "");
        }
    }
}
