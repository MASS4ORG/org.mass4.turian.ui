namespace Turian.Engine.UI;

/// <summary>
/// Applies a subset of layout declarations from a <c>.ui</c> inline <c>style</c> onto a
/// Guinevere <see cref="LayoutNode"/>. Class-based <c>.pss</c> resolution is a separate step; this
/// only handles literal inline declarations. <c>position: absolute</c>, its offsets and <c>aspect-ratio</c> need the
/// whole style at once, so they are applied by <c>ApplyPlacement</c>.
/// </summary>
public static class UiStyleApplier
{
    static readonly Dictionary<string, Action<LayoutNode, string>> declarations = new(StringComparer.Ordinal)
    {
        ["flex-direction"] = static (node, value) =>
            node.Direction(value is "row" or "row-reverse" ? Axis.Horizontal : Axis.Vertical),
        ["gap"] = static (node, value) => ApplyFloat(value, static (target, number) => target.Gap(number), node),
        ["flex-grow"] = ApplyGrow,
        ["align-self"] = static (node, value) => node.AlignSelf(AlignFraction(value)),
        ["align-items"] = static (node, value) => node.AlignContentX(AlignFraction(value)),
        ["justify-content"] = static (node, value) => node.AlignContentY(AlignFraction(value)),
        ["width"] = static (node, value) => ApplyLength(value, node, static (n, v) => n.Width(v), static (n, v) => n.Width(Size.Percentage(v))),
        ["height"] = static (node, value) => ApplyLength(value, node, static (n, v) => n.Height(v), static (n, v) => n.Height(Size.Percentage(v))),
        ["min-width"] = static (node, value) => ApplyConstraint(value, node, static (n, v) => n.MinWidth(v)),
        ["max-width"] = static (node, value) => ApplyConstraint(value, node, static (n, v) => n.MaxWidth(v)),
        ["min-height"] = static (node, value) => ApplyConstraint(value, node, static (n, v) => n.MinHeight(v)),
        ["max-height"] = static (node, value) => ApplyConstraint(value, node, static (n, v) => n.MaxHeight(v)),
        ["padding"] = static (node, value) => ApplyBox(value, node.Padding, node.Padding, node.Padding),
        ["margin"] = static (node, value) => ApplyBox(value, node.Margin, node.Margin, node.Margin),
    };

    static readonly Dictionary<string, float> alignments = new(StringComparer.Ordinal)
    {
        ["center"] = 0.5f,
        ["middle"] = 0.5f,
        ["flex-end"] = 1f,
        ["end"] = 1f,
        ["right"] = 1f,
        ["bottom"] = 1f,
    };

    /// <summary>Applies every recognised declaration in <paramref name="style"/> to <paramref name="node"/>.</summary>
    /// <param name="node">The layout node being configured (must be in the build pass).</param>
    /// <param name="style">Parsed <c>prop → value</c> declarations.</param>
    public static void Apply(LayoutNode node, IReadOnlyDictionary<string, string> style)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(style);

        foreach (var (prop, raw) in style)
        {
            if (declarations.TryGetValue(prop, out var apply))
            {
                apply(node, raw.Trim());
            }
        }
    }

    /// <summary>
    /// Takes an element with <c>position: absolute</c> out of the flow and pins it with <c>left</c>, <c>top</c>,
    /// <c>right</c> and <c>bottom</c>, and derives the unset axis from <c>aspect-ratio</c>. Call after the sizes are
    /// applied, in both passes from the same site, since it may build helper nodes beside <paramref name="node"/>.
    /// </summary>
    internal static void ApplyPlacement(Gui gui, LayoutNode node, Func<string, string?> style)
    {
        var absolute = style("position")?.Trim() == "absolute";
        var hasRatio = TryAspect(style("aspect-ratio"), out var ratio);
        if (!absolute && !hasRatio)
        {
            return;
        }

        var left = Offset(style, "left");
        var top = Offset(style, "top");
        var right = Offset(style, "right");
        var bottom = Offset(style, "bottom");
        // Which helpers exist depends only on the declarations, so both passes build the same nodes. A node cannot read
        // its own size or the other axis of one, so a helper holds it and layout runs again until they agree.
        var pin = absolute && ((left is null && right is not null) || (top is null && bottom is not null))
            ? gui.Node().HitTestVisible(false)
            : null;
        LayoutNode? aspect = null;
        LayoutNode? aspectWidth = null;
        if (hasRatio)
        {
            aspect = gui.Node().HitTestVisible(false);
            using (aspect.Enter())
            {
                aspectWidth = gui.Node().HitTestVisible(false);
            }
        }

        if (gui.Pass != Pass.Pass1Build)
        {
            return;
        }

        // A widget that already placed itself, such as a popup, keeps its own position.
        var placing = absolute && !node.Style.IsAbsolute;
        if (placing)
        {
            Stretch(node, left, right, top, bottom);
        }

        if (hasRatio)
        {
            KeepRatio(node, aspect!.Absolute(0, 0), aspectWidth!, ratio);
        }

        pin?.Absolute(0, 0).Width(Size.PercentOf(node)).Height(Size.PercentOf(node));
        if (placing)
        {
            node.Absolute(
                left ?? (right is { } r ? Size.Percentage(1f) - r - Size.PercentOf(pin!) : 0f),
                top ?? (bottom is { } b ? Size.Percentage(1f) - b - Size.PercentOf(pin!) : 0f));
        }
    }

    // Two opposite offsets set the size of an axis that has none.
    static void Stretch(LayoutNode node, Size? left, Size? right, Size? top, Size? bottom)
    {
        if (node.Style.Width is null && left is { } l && right is { } r)
        {
            node.Width(Size.Percentage(1f) - l - r);
            node.MinWidth(node.Style.MinWidth ?? 0f);
        }

        if (node.Style.Height is null && top is { } t && bottom is { } b)
        {
            node.Height(Size.Percentage(1f) - t - b);
            node.MinHeight(node.Style.MinHeight ?? 0f);
        }
    }

    // Guinevere's ratio term reads the node's own width for a height only when out of the flow, and its own height
    // for a width only inside a column, hence the helper's shape.
    static void KeepRatio(LayoutNode node, LayoutNode helper, LayoutNode inner, float ratio)
    {
        if (node.Style.Width is not null && node.Style.Height is null)
        {
            helper.Width(Size.PercentOf(node)).Height(Size.Ratio(1f / ratio));
            node.Height(Size.PercentOf(helper));
        }
        else if (node.Style.Height is not null && node.Style.Width is null)
        {
            helper.Height(Size.PercentOf(node));
            inner.Height(Size.Percentage(1f)).Width(Size.Ratio(ratio));
            node.Width(Size.PercentOf(inner));
        }
    }

    static Size? Offset(Func<string, string?> style, string property) =>
        UiValue.TryLength(style(property)?.Trim(), out var value, out var percent)
            ? percent ? Size.Percentage(value) : Size.Pixels(value)
            : null;

    /// <summary>Reads a width-to-height ratio written as <c>16/9</c>, <c>16:9</c> or a single number.</summary>
    internal static bool TryAspect(string? text, out float ratio)
    {
        ratio = 0f;
        var parts = text?.Split(['/', ':'], StringSplitOptions.TrimEntries) ?? [];
        var height = 1f;
        if (parts.Length is < 1 or > 2 || !UiValue.TryFloat(parts[0], out var width)
            || (parts.Length == 2 && !UiValue.TryFloat(parts[1], out height)))
        {
            return false;
        }

        ratio = width / height;
        return float.IsFinite(ratio) && ratio > 0f;
    }

    static void ApplyFloat(string value, Func<LayoutNode, float, LayoutNode> apply, LayoutNode node)
    {
        if (UiValue.TryFloat(value, out var number))
        {
            apply(node, number);
        }
    }

    static void ApplyConstraint(string value, LayoutNode node, Func<LayoutNode, float, LayoutNode> apply)
    {
        if (UiValue.TryLength(value, out var number, out _))
        {
            apply(node, number);
        }
    }

    static void ApplyGrow(LayoutNode node, string value)
    {
        if (UiValue.TryFloat(value, out var grow) && grow > 0f)
        {
            node.Expand();
        }
    }

    static void ApplyLength(string value, LayoutNode node, Func<LayoutNode, float, LayoutNode> px,
        Func<LayoutNode, float, LayoutNode> percent)
    {
        if (!UiValue.TryLength(value, out var v, out var isPercent))
        {
            return;
        }

        if (isPercent)
        {
            percent(node, v);
        }
        else
        {
            px(node, v);
        }
    }

    static void ApplyBox(
        string value,
        Func<Size, LayoutNode> all,
        Func<Size, Size, LayoutNode> hv,
        Func<Size, Size, Size, Size, LayoutNode> tblr)
    {
        var parts = value.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var n = new float[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!UiValue.TryLength(parts[i], out n[i], out _))
            {
                return;
            }
        }

        switch (parts.Length)
        {
            case 1: all(n[0]); break;
            case 2: hv(n[1], n[0]); break; // CSS order is vertical horizontal; Guinevere wants (h, v)
            case 4: tblr(n[0], n[1], n[2], n[3]); break;
        }
    }

    static float AlignFraction(string value) => alignments.GetValueOrDefault(value);
}
