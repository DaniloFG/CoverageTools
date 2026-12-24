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

    private static readonly IReadOnlyDictionary<int, Mark> Colors = new Dictionary<int, Mark>
    {
        [0x3B9A3B] = Mark.Covered,
        [0xC27D00] = Mark.PartiallyCovered,
        [0xDC3C41] = Mark.NotCovered,
    };

    /// <summary>Whether there is a stripe beside the text.</summary>
    public bool HasMargin =>
        AutomationElement.FromHandle(app.MainWindow).Find(AutomationIds.Margin) is { } margin && margin.Current.BoundingRectangle is { IsEmpty: false, Width: > 0 };

    /// <summary>What the stripe says as a whole.</summary>
    public string MarginText => Margin.Text();

    /// <summary>Where the caret is: the file, the line and the column, both counting from 1.</summary>
    public (string Path, int Line, int Column) Caret => app.Dte(dte =>
    {
        var caret = ((EnvDTE.TextSelection)dte.ActiveDocument.Selection).ActivePoint;
        return (dte.ActiveDocument.FullName, caret.Line, caret.LineCharOffset);
    });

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
    public IReadOnlyDictionary<int, Mark> ReadMarks()
    {
        var stripe = (int)Margin.Current.BoundingRectangle.Left + FilledColumn;
        var lines = FindLines().ToArray();
        var colors = Photo.ColorsAt(lines.Select(line => new Point(stripe, MiddleOf(line.Value))).ToArray());
        var marks = new Dictionary<int, Mark>();
        for (var index = 0; index < lines.Length; index++)
        {
            if (Colors.TryGetValue(colors[index].ToArgb() & 0xFFFFFF, out var mark))
            {
                marks[lines[index].Key] = mark;
            }
        }

        return marks;
    }

    /// <summary>Rests the mouse on the stripe beside a line, and reads the tip that opens.</summary>
    public string ReadTip(int line)
    {
        var margin = Margin;
        margin.HoverAt(new Point((int)margin.Current.BoundingRectangle.Left + FilledColumn, MiddleOf(FindLines()[line])));
        return app.FindElement("the tip of the stripe", new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ToolTip)).Text();
    }

    /// <summary>The colour behind a line, right of its text.</summary>
    public Color ReadBackground(Rectangle line) => Photo.ColorsAt([new Point(line.Right + 60, MiddleOf(line))])[0];

    /// <summary>Writes a line before the first one, without saving.</summary>
    public void InsertLineAtTheTop(string text) => app.Dte(dte =>
        ((EnvDTE.TextDocument)dte.ActiveDocument.Object("TextDocument")).StartPoint.CreateEditPoint().Insert(text + "\n"));

    public void Undo() => app.Dte(dte => dte.ActiveDocument.Undo());

    /// <summary>Closes the document without saving it.</summary>
    public void Close() => app.Dte(dte => dte.ActiveDocument.Close(EnvDTE.vsSaveChanges.vsSaveChangesNo));

    private static int MiddleOf(Rectangle line) => line.Top + (line.Height / 2);
}
