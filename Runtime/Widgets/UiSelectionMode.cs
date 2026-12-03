namespace Turian.Engine.UI;

/// <summary>How many items of a button group stay selected after they are activated.</summary>
[PublicAPI]
public enum UiSelectionMode
{
    /// <summary>The items are actions and keep no selection.</summary>
    None,

    /// <summary>Exactly one item is selected, as in a segmented control.</summary>
    Single,

    /// <summary>Any number of items are selected, as in a row of toggle buttons.</summary>
    Multiple,
}
