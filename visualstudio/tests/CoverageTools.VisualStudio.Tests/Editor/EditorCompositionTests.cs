using System.ComponentModel.Composition;
using System.ComponentModel.Composition.Hosting;
using System.Windows.Media;
using CoverageTools.Core.Tests.Support;
using CoverageTools.VisualStudio.Editor;
using CoverageTools.VisualStudio.Services;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Classification;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Text.Outlining;
using Moq;

namespace CoverageTools.VisualStudio.Tests.Editor;

/// <summary>How the editor finds the parts. When one cannot be put together, Visual Studio goes on without it and says nothing.</summary>
public class EditorCompositionTests
{
    [WpfFact]
    public void The_margin_is_left_of_the_line_numbers_of_files()
    {
        using var container = Compose();
        var margin = Assert.Single(container.GetExports<IWpfTextViewMarginProvider, IDictionary<string, object>>());

        Assert.IsType<CoverageMarginProvider>(margin.Value);
        Assert.Equal(CoverageMargin.Name, margin.Metadata["Name"]);
        Assert.Equal(PredefinedMarginNames.LeftSelection, margin.Metadata["MarginContainer"]);
        Assert.Equal([PredefinedMarginNames.Spacer], Names(margin.Metadata["Before"]));
        AssertIsOfFiles(margin.Metadata);
    }

    /// <summary>One instance is told of the editors and is asked to move in them.</summary>
    [WpfFact]
    public void The_background_and_the_navigator_are_told_of_the_editors_of_files()
    {
        using var container = Compose();
        var listeners = container.GetExports<IWpfTextViewCreationListener, IDictionary<string, object>>().ToArray();

        Assert.All(listeners, listener => AssertIsOfFiles(listener.Metadata));
        Assert.Equal(2, listeners.Length);
        Assert.Single(listeners, listener => listener.Value is CoverageBackground);
        var navigator = Assert.Single(listeners, listener => listener.Value is UncoveredLineNavigator);
        Assert.Same(container.GetExportedValue<IUncoveredLineNavigator>(), navigator.Value);
    }

    [WpfFact]
    public void The_background_is_behind_the_text_and_all_that_marks_it()
    {
        using var container = Compose();
        var layer = Assert.Single(container.GetExports<AdornmentLayerDefinition, IDictionary<string, object>>());

        Assert.Equal(CoverageBackground.LayerName, layer.Metadata["Name"]);
        Assert.Equal(
            [
                PredefinedAdornmentLayers.BlockStructure,
                PredefinedAdornmentLayers.CurrentLineHighlighter,
                PredefinedAdornmentLayers.Selection,
                PredefinedAdornmentLayers.Text,
                PredefinedAdornmentLayers.TextMarker,
            ],
            Names(layer.Metadata["Before"]).OrderBy(name => name, StringComparer.Ordinal));
        Assert.Empty(Names(layer.Metadata["After"]));
    }

    [WpfFact]
    public void The_colours_are_in_Fonts_and_Colors()
    {
        using var container = Compose();
        var formats = container.GetExports<EditorFormatDefinition, IDictionary<string, object>>();

        Assert.Equal(
            [
                ("CoverageTools.Covered", "Coverage Tools: Covered line", "#FF3B9A3B"),
                ("CoverageTools.NotCovered", "Coverage Tools: Not covered line", "#FFDC3C41"),
                ("CoverageTools.PartiallyCovered", "Coverage Tools: Partially covered line", "#FFC27D00"),
            ],
            formats
                .Select(format => ((string)format.Metadata["Name"], format.Value.DisplayName, $"{format.Value.BackgroundColor}"))
                .OrderBy(format => format.Item1, StringComparer.Ordinal));
        Assert.All(formats, format =>
        {
            Assert.Equal(true, format.Metadata["UserVisible"]);
            Assert.False(format.Value.ForegroundCustomizable);
            Assert.Equal(format.Value.BackgroundColor, format.Value.CreateResourceDictionary()[EditorFormatDefinition.BackgroundColorId] as Color?);
        });
    }

    private static void AssertIsOfFiles(IDictionary<string, object> metadata)
    {
        Assert.Equal(["text"], Names(metadata["ContentTypes"]));
        Assert.Equal([PredefinedTextViewRoles.PrimaryDocument], Names(metadata["TextViewRoles"]));
    }

    private static IEnumerable<string> Names(object metadata) => ((IEnumerable<string>)metadata).Where(name => name is not null);

    /// <summary>Every part of the editor, with stand-ins for what Visual Studio and the service give.</summary>
    private static CompositionContainer Compose()
    {
        var parts = typeof(CoverageMargin).Assembly.GetTypes().Where(type => type.Namespace == typeof(CoverageMargin).Namespace);
        var container = new CompositionContainer(new TypeCatalog(parts));
        container.ComposeExportedValue<ICoverageToolsService>(new FakeCoverageToolsService());
        container.ComposeExportedValue(Mock.Of<ITextDocumentFactoryService>());
        container.ComposeExportedValue(Mock.Of<IEditorFormatMapService>());
        container.ComposeExportedValue(Mock.Of<IOutliningManagerService>());
        container.ComposeExportedValue(EditorScene.ThisThread());
        return container;
    }
}
