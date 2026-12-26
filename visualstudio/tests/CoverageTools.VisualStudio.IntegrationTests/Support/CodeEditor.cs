using System.Drawing;
using System.Windows.Automation;
using System.Windows.Automation.Text;
using CoverageTools.VisualStudio.IntegrationTests.Harness;

namespace CoverageTools.VisualStudio.IntegrationTests.Support;

/// <summary>The editor of the active document, with the stripe that the extension puts beside its lines.</summary>
public sealed class CodeEditor(VisualStudioApp app)
{
    // Of the 8 pixels of the stripe, where all three shapes of a mark are filled: a whole bar, the left half of one, and the frame of an empty one.
    private const int FilledColumn = 2;

    // How much of the colour of a mark is in the background that it gives a line.
    private const double BackgroundStrength = 0.15;

    private static readonly IReadOnlyDictionary<Mark, Color> Colors = new Dictionary<Mark, Color>
    {
        [Mark.Covered] = Color.FromArgb(0x3B, 0x9A, 0x3B),
        [Mark.PartiallyCovered] = Color.FromArgb(0xC2, 0x7D, 0x00),
        [Mark.NotCovered] = Color.FromArgb(0xDC, 0x3C, 0x41),
    };

    /// <summary>Whether there is a stripe beside the text.</summary>
    public bool HasMargin =>
        AutomationElement.FromHandle(app.MainWindow).Find(AutomationIds.Margin)?.Current.BoundingRectangle is { IsEmpty: false, Width: > 0 };

    /// <summary>What the stripe says as a whole.</summary>
    public string MarginText => Margin.Text();

    /// <summary>Where the caret is: the file, the line and the column, both counting from 1. Nowhere, while no file is open.</summary>
    public (string? Path, int Line, int Column) Caret => app.Dte<(string?, int, int)>(dte =>
    {
        if (dte.ActiveDocument is not { } document) return default;
        var caret = ((EnvDTE.TextSelection)document.Selection).ActivePoint;
        return (document.FullName, caret.Line, caret.LineCharOffset);
    });

    /// <summary>The files with changes that are only in memory.</summary>
    public IReadOnlyList<string> Unsaved => app.Dte(dte =>
        dte.Documents.Cast<EnvDTE.Document>().Where(document => !document.Saved).Select(document => document.FullName).ToArray());

    private AutomationElement Margin => app.FindElement(AutomationIds.Margin);

    // The Output window is an editor too: this one is beside the stripe.
    private AutomationElement TextView => Wait.For(
        "the text beside the stripe",
        () =>
        {
            var margin = Margin.Current.BoundingRectangle;
            return AutomationElement.FromHandle(app.MainWindow)
                .FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.IsTextPatternAvailableProperty, true))
                .Cast<AutomationElement>()
                .FirstOrDefault(view => view.Current.BoundingRectangle is var text
                    && text.Left >= margin.Left && text.Top <= margin.Top + 2 && text.Bottom >= margin.Bottom - 2);
        },
        TimeSpan.FromSeconds(30));

    /// <summary>Where the lines of the file that have text are on the screen, by their number. Those out of sight are not there.</summary>
    public IReadOnlyDictionary<int, Rectangle> FindLines()
    {
        var view = TextView;
        var inSight = view.Current.BoundingRectangle;
        var lines = new Dictionary<int, Rectangle>();
        var line = ((TextPattern)view.GetCurrentPattern(TextPattern.Pattern)).DocumentRange.Clone();
        line.MoveEndpointByRange(TextPatternRangeEndpoint.End, line, TextPatternRangeEndpoint.Start);
        line.ExpandToEnclosingUnit(TextUnit.Line);
        var number = 1;
        do
        {
            // A blank line has nothing to go around, and the first one in sight can stick out by a pixel.
            if (line.GetBoundingRectangles().FirstOrDefault() is { IsEmpty: false, Height: > 0 } bounds
                && bounds.Top + (bounds.Height / 2) is var middle && middle > inSight.Top && middle < inSight.Bottom)
            {
                lines[number] = Rectangle.FromLTRB((int)bounds.Left, (int)bounds.Top, (int)bounds.Right, (int)bounds.Bottom);
            }

            number++;
        }
        while (line.Move(TextUnit.Line, 1) == 1);
        return lines;
    }

    /// <summary>How the lines in sight are marked, by the colours in the stripe. Those without a mark are not there.</summary>
    public IReadOnlyList<(int Line, Mark Mark)> ReadMarks()
    {
        var stripe = (int)Margin.Current.BoundingRectangle.Left + FilledColumn;

        // Visual Studio 2026 washes the line of the caret from side to side, and the stripe with it.
        return Read(_ => stripe, Colors, tolerance: 24);
    }

    /// <summary>The same, by the colours behind the text.</summary>
    public IReadOnlyList<(int Line, Mark Mark)> ReadBackgrounds()
    {
        // Below the last line there is nothing but the colour of the editor.
        var view = TextView.Current.BoundingRectangle;
        var plain = Photo.ColorsAt([new Point((int)view.Left + 200, (int)view.Bottom - 10)])[0];
        return Read(line => line.Right + 60, Colors.ToDictionary(color => color.Key, color => Tint(plain, color.Value)), tolerance: 2);
    }

    /// <summary>Rests the mouse on the stripe beside a line, and reads the tip that opens.</summary>
    public string ReadTip(int line)
    {
        var margin = Margin;
        margin.HoverAt(new Point((int)margin.Current.BoundingRectangle.Left + FilledColumn, MiddleOf(FindLines()[line])));
        return app.FindElement("the tip of the stripe", new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ToolTip)).Text();
    }

    /// <summary>Writes something at the very beginning, without saving.</summary>
    public void InsertAtTheTop(string text) => app.Dte(dte =>
        ((EnvDTE.TextDocument)dte.ActiveDocument.Object("TextDocument")).StartPoint.CreateEditPoint().Insert(text));

    public void Undo() => app.Dte(dte => dte.ActiveDocument.Undo());

    /// <summary>Closes the document without saving it.</summary>
    public void Close() => app.Dte(dte => dte.ActiveDocument.Close(EnvDTE.vsSaveChanges.vsSaveChangesNo));

    /// <summary>Closes all that is open without saving it.</summary>
    public void CloseAll() => app.Dte(dte => dte.Documents.CloseAll(EnvDTE.vsSaveChanges.vsSaveChangesNo));

    private IReadOnlyList<(int Line, Mark Mark)> Read(Func<Rectangle, int> column, IReadOnlyDictionary<Mark, Color> colors, int tolerance)
    {
        var lines = FindLines().OrderBy(line => line.Key).ToArray();
        var seen = Photo.ColorsAt(lines.Select(line => new Point(column(line.Value), MiddleOf(line.Value))).ToArray());
        return lines
            .Zip(seen, (line, color) => (line.Key, Marks: colors.Where(known => AreClose(known.Value, color, tolerance)).Select(known => known.Key).ToArray()))
            .Where(line => line.Marks.Length > 0)
            .Select(line => (line.Key, line.Marks.Single()))
            .ToArray();
    }

    private static Color Tint(Color plain, Color mark) =>
        Color.FromArgb(Tint(plain.R, mark.R), Tint(plain.G, mark.G), Tint(plain.B, mark.B));

    private static int Tint(int plain, int mark) => (int)Math.Round(plain + ((mark - plain) * BackgroundStrength));

    private static bool AreClose(Color one, Color other, int tolerance) =>
        Math.Abs(one.R - other.R) <= tolerance && Math.Abs(one.G - other.G) <= tolerance && Math.Abs(one.B - other.B) <= tolerance;

    private static int MiddleOf(Rectangle line) => line.Top + (line.Height / 2);
}
