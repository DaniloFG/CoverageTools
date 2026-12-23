using System.ComponentModel.Composition;
using CoverageTools.VisualStudio.Services;

namespace CoverageTools.VisualStudio.Editor;

/// <inheritdoc />
[Export(typeof(IUncoveredLineNavigator))]
internal sealed class UncoveredLineNavigator : IUncoveredLineNavigator
{
    public bool CanMove => throw new NotImplementedException();

    public void MoveNext() => throw new NotImplementedException();

    public void MovePrevious() => throw new NotImplementedException();
}
