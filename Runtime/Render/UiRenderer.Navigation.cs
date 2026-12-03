namespace Turian.Engine.UI;

public sealed partial class UiRenderer
{
    readonly List<(UiElement Element, string Id, string Scope)> navigationControls = [];
    readonly Dictionary<(string Scope, Guid Id), string> navigationIds = [];
    string navigationScope = string.Empty;
    int navigationScopeSequence;
    string? initialFocusId;
    readonly Dictionary<string, string> navigationNames = new(StringComparer.Ordinal);
    static readonly (FocusDirection Direction, string Attribute)[] directionAttributes =
    [
        (FocusDirection.Left, "focus-left"), (FocusDirection.Right, "focus-right"),
        (FocusDirection.Up, "focus-up"), (FocusDirection.Down, "focus-down")
    ];

    internal void RegisterNavigation(Gui gui, UiElement el, bool defaultFocusable = true, bool claimsArrowKeys = false)
    {
        var focusable = UiValue.TryBool(Attr(el, "focusable"), out var value) ? value : defaultFocusable;
        if (!focusable && !defaultFocusable)
        {
            return;
        }
        var enabled = IsEnabled(el) && focusable;
        gui.RegisterFocusable(enabled, enabled, claimsArrowKeys: claimsArrowKeys);
        navigationControls.Add((el, gui.CurrentNode.Id, navigationScope));
        if (el.AuthoredId is { } authoredId)
        {
            navigationIds[(navigationScope, authoredId)] = gui.CurrentNode.Id;
        }
        if (el.Name is { Length: > 0 } name)
        {
            navigationNames[name] = gui.CurrentNode.Id;
        }
    }

    internal bool Activate(Gui gui, UiElement el)
    {
        RegisterNavigation(gui, el);
        if (gui.Pass != Pass.Pass2Render || !IsEnabled(el))
        {
            return false;
        }
        if (gui.GetInteractable().OnClick())
        {
            gui.RequestFocus(FocusReason.Mouse);
            return true;
        }
        return gui.HasFocus() && gui.IsAcceptPressed;
    }

    void FinishNavigation(Gui gui)
    {
        foreach (var (element, id, scope) in navigationControls)
        {
            gui.Focus.SetNavigationLinks(id, FocusTarget(element, "focus-next", scope), FocusTarget(element, "focus-previous", scope));
            foreach (var (direction, attribute) in directionAttributes)
            {
                gui.Focus.SetDirectionalNeighbor(id, direction, FocusTarget(element, attribute, scope));
            }
            NavigateExplicitTab(gui, element, id);
        }

        if (gui.Pass != Pass.Pass2Render)
        {
            return;
        }
        if (!gui.Focus.HasAnyFocus)
        {
            SetInitialFocus(gui);
        }
        CancelDocument(gui);
    }

    void CancelDocument(Gui gui)
    {
        if (gui.IsCancelPressed && cancelClaims == 0
            && (navigationControls.Exists(control => gui.HasFocus(control.Id))
                || collectionFocusOwners.Any(gui.HasFocusWithin))
            && document.CancelHandler is { } handler && Handlers.TryGetValue(handler, out var cancel))
        {
            cancel();
        }
    }

    void NavigateExplicitTab(Gui gui, UiElement element, string id)
    {
        var explicitTab = Attr(element, "focus-next") is not null || Attr(element, "focus-previous") is not null;
        gui.Focus.SetClaimsTab(id, explicitTab);
        if (gui.Pass != Pass.Pass2Render || !explicitTab || !gui.HasFocus(id)
            || !gui.Input.IsKeyPressed(KeyboardKey.Tab))
        {
            return;
        }
        var reverse = gui.Input.IsKeyDown(KeyboardKey.LeftShift) || gui.Input.IsKeyDown(KeyboardKey.RightShift);
        gui.Focus.Navigate(reverse ? FocusDirection.Previous : FocusDirection.Next);
    }

    void SetInitialFocus(Gui gui)
    {
        var preferred = document.InitialFocus is { } name ? navigationNames.GetValueOrDefault(name) : null;
        var available = navigationControls.Where(control => IsEnabled(control.Element)
            && (!UiValue.TryBool(Attr(control.Element, "focusable"), out var enabled) || enabled)).ToList();
        var initial = available.Find(control => control.Id == preferred);
        if (initial.Id is null)
        {
            initial = available.FirstOrDefault();
        }
        if (initial.Id is { } id)
        {
            initialFocusId = id;
            gui.RequestFocus(id);
        }
    }

    /// <summary>
    /// Whether focus still rests on the control the document focused when it opened, which nobody chose, so it must not
    /// open a tooltip by itself. Ends for good once focus moves to another control.
    /// </summary>
    bool IsInitialFocus(Gui gui)
    {
        var current = gui.Focus.CurrentFocusedId;
        if (initialFocusId is not null && current is not null && current != initialFocusId)
        {
            initialFocusId = null;
        }

        return initialFocusId is not null && current == initialFocusId;
    }

    string? FocusTarget(UiElement el, string attribute, string scope)
    {
        if (Attr(el, attribute) is not { } value) { return null; }
        value = value.TrimStart('#');
        if (!value.StartsWith("id:", StringComparison.Ordinal) && navigationNames.TryGetValue(value, out var named))
        {
            return named;
        }
        var identity = value.StartsWith("id:", StringComparison.Ordinal) ? value[3..] : value;
        if (!Guid.TryParse(identity, out var id)) { return null; }
        while (true)
        {
            if (navigationIds.TryGetValue((scope, id), out var target)) { return target; }
            if (scope.Length == 0) { return null; }
            scope = scope[..scope.LastIndexOf('/')];
        }
    }

    string EnterNavigationScope()
    {
        var outer = navigationScope;
        navigationScope += "/" + navigationScopeSequence++;
        return outer;
    }

    /// <summary>Queues a focus move out of a control, applied after the frame's controls have registered.</summary>
    internal void LeaveFocus(FocusDirection direction) => focusExit = direction;

    /// <summary>Marks Cancel as taken by a control this pass.</summary>
    internal void ClaimCancel() => cancelClaims++;
}
