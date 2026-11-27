namespace Turian.Editor.UI;

/// <summary>Kind of a node in a <see cref="UiSourceTree"/>.</summary>
public enum UiNodeKind
{
    /// <summary>Synthetic container of every top-level node.</summary>
    Document,
    /// <summary>An element with its start tag, children and optional end tag.</summary>
    Element,
    /// <summary>Character data between markup.</summary>
    Text,
    /// <summary>An XML comment.</summary>
    Comment,
    /// <summary>A CDATA section.</summary>
    CData,
    /// <summary>A processing instruction other than the XML declaration.</summary>
    ProcessingInstruction,
    /// <summary>The XML declaration.</summary>
    Declaration,
    /// <summary>A document type declaration.</summary>
    DocType,
    /// <summary>Source that could not be interpreted, kept verbatim.</summary>
    Error,
}

/// <summary>Kind of a lexical token; the tokens of a tree cover its source without gaps.</summary>
public enum UiTokenKind
{
    /// <summary>Markup punctuation such as <c>&lt;</c>, <c>&lt;/</c>, <c>&gt;</c>, <c>/&gt;</c> and <c>=</c>.</summary>
    Punctuation,
    /// <summary>An element or attribute name.</summary>
    Name,
    /// <summary>Whitespace inside a tag or between nodes.</summary>
    Whitespace,
    /// <summary>A quoted (or recovered unquoted) attribute value including its quotes.</summary>
    AttributeValue,
    /// <summary>Character data that is not only whitespace.</summary>
    Text,
    /// <summary>A whole comment.</summary>
    Comment,
    /// <summary>A whole CDATA section.</summary>
    CData,
    /// <summary>A whole processing instruction.</summary>
    ProcessingInstruction,
    /// <summary>The whole XML declaration.</summary>
    Declaration,
    /// <summary>A whole document type declaration.</summary>
    DocType,
    /// <summary>Unrecognised source.</summary>
    Error,
}

/// <summary>Half-open character range of the source.</summary>
/// <param name="Start">First character offset.</param>
/// <param name="End">Offset after the last character.</param>
public readonly record struct UiSpan(int Start, int End)
{
    /// <summary>Number of characters in the span.</summary>
    public int Length => End - Start;
}

/// <summary>A lexical token with its exact span.</summary>
/// <param name="Kind">Token kind.</param>
/// <param name="Span">Source range of the token.</param>
public readonly record struct UiToken(UiTokenKind Kind, UiSpan Span);

/// <summary>A source problem with a 1-based line and column.</summary>
/// <param name="Message">Human readable description.</param>
/// <param name="Offset">Character offset of the problem.</param>
/// <param name="Line">1-based line.</param>
/// <param name="Column">1-based column.</param>
public readonly record struct UiDiagnostic(string Message, int Offset, int Line, int Column)
{
    /// <inheritdoc />
    public override string ToString() => $"{Line}:{Column}: {Message}";
}

/// <summary>Identity of an element that survives edits made elsewhere in the same document.</summary>
/// <param name="Value">Session-unique number.</param>
public readonly record struct UiNodeId(int Value)
{
    /// <inheritdoc />
    public override string ToString() => "#" + Value;
}

/// <summary>Replacement of <see cref="Length"/> characters at <see cref="Start"/> with <see cref="Text"/>.</summary>
/// <param name="Start">Offset in the source the patch applies to.</param>
/// <param name="Length">Number of characters removed.</param>
/// <param name="Text">Characters inserted.</param>
public readonly record struct UiTextPatch(int Start, int Length, string Text);

/// <summary>Minimal text patches that turn one tree into the next, plus identity bookkeeping.</summary>
public sealed class UiEdit
{
    /// <summary>Creates an edit from hand-made patches; <see cref="UiSourceTree.Apply"/> validates them.</summary>
    public UiEdit(UiSourceTree source, string description, IReadOnlyList<UiTextPatch> patches,
        IReadOnlyList<UiNodeId?> elementIds, int? focusIndex = null, string? coalesceKey = null)
    {
        Source = source;
        Description = description;
        Patches = patches;
        ElementIds = elementIds;
        FocusIndex = focusIndex;
        CoalesceKey = coalesceKey;
    }

    /// <summary>Tree the patches were computed against.</summary>
    public UiSourceTree Source { get; }
    /// <summary>Short description of the edit.</summary>
    public string Description { get; }
    /// <summary>Non-overlapping patches in terms of the source tree's text.</summary>
    public IReadOnlyList<UiTextPatch> Patches { get; }
    /// <summary>Preorder element ids of the result; null entries are new elements.</summary>
    public IReadOnlyList<UiNodeId?> ElementIds { get; }
    /// <summary>Preorder index in the result of the element to select afterwards, if any.</summary>
    public int? FocusIndex { get; }
    /// <summary>Consecutive edits with the same key (typing) merge into one undo step.</summary>
    public string? CoalesceKey { get; }
}
