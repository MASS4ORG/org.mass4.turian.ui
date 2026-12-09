using Gaya.Sdk;
using Microsoft.Extensions.DependencyInjection;

namespace Turian.Tests;

/// <summary>A disposable project whose workspace offers the UI document kind over real editor services.</summary>
sealed class UiDocumentProject : IDisposable
{
    public const string Source = """
        <UI>
          <VisualElement name="root" style="flex-grow: 1">
            <Label name="title" text="Hello" />
            <Label name="other" text="World" />
            <Button name="go">Go</Button>
          </VisualElement>
        </UI>
        """;

    readonly ServiceProvider services;
    string? stored;

    /// <param name="readOnly">Whether the project's policy forbids writing.</param>
    public UiDocumentProject(Func<string, bool>? readOnly = null)
    {
        Directory.CreateDirectory(Path.Combine(Root, "Assets"));
        Settings.Set(new AppSettings { ProjectAbsoluteDir = Root });
        EditorSettings = Substitute.For<IEditorSettings>();
        EditorSettings.TryRead(UiWorkspaceStore.PageId, "Documents", SettingsScope.Personal, out Arg.Any<object?>())
            .Returns(call =>
            {
                call[3] = stored;
                return stored is not null;
            });
        EditorSettings.Write(UiWorkspaceStore.PageId, "Documents", SettingsScope.Personal, Arg.Any<object?>())
            .Returns(call =>
            {
                stored = (string?)call[3];
                return new SettingsChange(true, SettingsScope.Personal);
            });
        services = new ServiceCollection().AddSingleton(Notifications).AddSingleton(Registry)
            .BuildServiceProvider();
        Workspace = new AssetWorkspace(Assets, Settings, null, services);
        Selection = new NodeInspectorController(Assets);
        var store = new UiWorkspaceStore(EditorSettings, Root);
        Host = new UiEditorHost
        {
            Workspace = Workspace,
            Selection = Selection,
            Store = () => store,
            IsReadOnlyPath = readOnly ?? (static _ => false),
        };
        Registration = Registry.Add(new UiDocumentKind(Host));
        Inspectors.Add(new UiInspectorModel());
    }

    public string Root { get; } = Directory.CreateTempSubdirectory("brick-ui-documents-").FullName;

    public AssetManager Assets { get; } = new();

    public SettingsService Settings { get; } = new();

    public EditorNotifications Notifications { get; } = new();

    public WorkspaceDocumentKindRegistry Registry { get; } = new();

    public InspectorSourceCatalog Inspectors { get; } = new();

    public IEditorSettings EditorSettings { get; }

    public AssetWorkspace Workspace { get; }

    public NodeInspectorController Selection { get; }

    public UiEditorHost Host { get; }

    /// <summary>The UI kind's registration, which a test disposes to take the kind away.</summary>
    public IDisposable Registration { get; }

    /// <summary>The stored workspace state of every document.</summary>
    public string? Stored => stored;

    /// <summary>Writes a UI source and its asset metadata under the project's assets.</summary>
    public (string Path, Asset Asset) Write(string name, string content = Source)
    {
        var path = Path.Combine(Root, "Assets", name);
        File.WriteAllText(path, content);
        var asset = new Asset { Id = Guid.NewGuid(), RelativePath = $"Assets/{name}" };
        File.WriteAllText(path + ".meta", Serializer.Serialize(asset));
        return (path, asset);
    }

    /// <summary>Opens a new UI source as a tab, brought up to date and with the file watched on every frame.</summary>
    public (AssetWrapper Tab, UiWorkspaceDocument Document, string Path) Open(string name, string content = Source)
    {
        var path = Write(name, content).Path;
        var tab = Workspace.Open(path)!;
        var document = (UiWorkspaceDocument)tab.Document!;
        document.ExternalCheckInterval = TimeSpan.Zero;
        document.BeginFrame();
        return (tab, document, path);
    }

    /// <summary>The messages posted to the user since the last call.</summary>
    public List<string> Reported()
    {
        var messages = new List<string>();
        while (Notifications.TryTake(out var notification))
        {
            messages.Add(notification.Message);
        }

        return messages;
    }

    /// <summary>The form the Inspector shows for the current selection.</summary>
    public InspectorForm Inspect() => Inspectors.Build(Selection.Selection.Objects, Selection.SelectedObject)!;

    /// <inheritdoc />
    public void Dispose()
    {
        Workspace.Dispose();
        services.Dispose();
        Directory.Delete(Root, recursive: true);
    }
}

/// <summary>Draws panels headlessly with a pointer a test moves and presses.</summary>
sealed class PanelDriver : IDisposable
{
    readonly SKSurface surface = SKSurface.Create(new SKImageInfo(900, 700));
    readonly Font font = Font.FromFamilyName("sans-serif", 14);
    readonly Gui gui;

    public PanelDriver()
    {
        Input.MousePosition.Returns(new Vector2(-1));
        Input.GetTypedCharacters().Returns(string.Empty);
        gui = new Gui { Input = Input };
        gui.Platform.Register<IClipboard>(Clipboard);
    }

    public IInputHandler Input { get; } = Substitute.For<IInputHandler>();

    /// <summary>The clipboard the panels copy to and paste from.</summary>
    public MemoryClipboard Clipboard { get; } = new();

    public void Draw(params IPanel[] panels)
    {
        gui.SetStage(Pass.Pass1Build);
        gui.BeginFrame(surface.Canvas, font, font);
        DrawPanels(panels);
        gui.CalculateLayout();
        gui.SetStage(Pass.Pass2Render);
        DrawPanels(panels);
        gui.Render();
        gui.EndFrame();
    }

    void DrawPanels(IPanel[] panels)
    {
        using (gui.Node().Expand().Direction(Axis.Horizontal).Enter())
        {
            foreach (var panel in panels)
            {
                using (gui.Node().Expand().Direction(Axis.Vertical).Enter())
                {
                    if (panel is UiCanvasPanel)
                    {
                        using (gui.Node(-1, 30).ExpandWidth().Direction(Axis.Horizontal).Enter())
                        {
                            panel.RenderHeader(gui, new(UiCanvasPanel.PanelId, "Canvas", default, true, null!));
                        }
                    }
                    panel.Render(gui);
                }
            }
        }
    }

    public IEnumerable<LayoutNode> Nodes() => Walk(gui.RootNode!);

    static IEnumerable<LayoutNode> Walk(LayoutNode node) => new[] { node }.Concat(node.Children.SelectMany(Walk));

    /// <summary>The drawn node whose id ends with a suffix.</summary>
    public LayoutNode Node(string id) => Nodes().First(node => node.Id.EndsWith(id, StringComparison.Ordinal));

    public bool Shows(string id) => Nodes().Any(node => node.Id.EndsWith(id, StringComparison.Ordinal));

    public void Click(IPanel panel, Vector2 position, GMouseButton button = GMouseButton.Left)
    {
        Input.MousePosition.Returns(position);
        Draw(panel);
        Input.IsMouseButtonPressed(button).Returns(true);
        Input.IsMouseButtonDown(button).Returns(true);
        Draw(panel);
        Input.IsMouseButtonPressed(button).Returns(false);
        Input.IsMouseButtonDown(button).Returns(false);
        Draw(panel);
        Input.MousePosition.Returns(new Vector2(-1));
        Draw(panel);
    }

    /// <summary>Clicks the middle of a drawn node.</summary>
    public void Click(IPanel panel, string id, GMouseButton button = GMouseButton.Left)
    {
        Draw(panel);
        var rect = Node(id).Rect;
        Click(panel, new Vector2(rect.X + rect.W / 2, rect.Y + rect.H / 2), button);
    }

    /// <summary>Drags between two positions without a click at the destination.</summary>
    public void Drag(IPanel panel, Vector2 from, Vector2 to) => Drag([panel], from, to);

    /// <summary>Drags between two positions while every panel is drawn, so a drop can land in any of them.</summary>
    public void Drag(IPanel[] panels, Vector2 from, Vector2 to)
    {
        Input.MousePosition.Returns(from);
        Draw(panels);
        Input.IsMouseButtonPressed(GMouseButton.Left).Returns(true);
        Input.IsMouseButtonDown(GMouseButton.Left).Returns(true);
        Draw(panels);
        Input.IsMouseButtonPressed(GMouseButton.Left).Returns(false);
        Input.MousePosition.Returns(to);
        Draw(panels);
        Draw(panels);
        Input.IsMouseButtonDown(GMouseButton.Left).Returns(false);
        Draw(panels);
        Draw(panels);
    }

    /// <inheritdoc />
    public void Dispose() => surface.Dispose();
}

/// <summary>A clipboard that keeps its text in memory.</summary>
sealed class MemoryClipboard : IClipboard
{
    /// <summary>The text on the clipboard.</summary>
    public string Text { get; private set; } = string.Empty;

    /// <inheritdoc />
    public string GetClipboardText() => Text;

    /// <inheritdoc />
    public void SetClipboardText(string text) => Text = text;
}
