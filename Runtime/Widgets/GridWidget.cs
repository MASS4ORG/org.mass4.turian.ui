namespace Turian.Engine.UI;

/// <summary>
/// A list whose items flow into <c>columns</c> per row, or as many <c>cell-width</c> cells as fit, each
/// <c>cell-height</c> tall (square by default).
/// </summary>
[PublicAPI]
[UiWidget(Category = "Layout", Description = "A scrolling grid of cells built from an item template.")]
public sealed class GridWidget : ListWidget
{
    /// <summary>The number of columns; unset fits as many <c>cell-width</c> cells as the width allows.</summary>
    public int? Columns { get; set; }

    private protected override bool IsGrid => true;

    private protected override int? FixedColumns => Columns;
}
