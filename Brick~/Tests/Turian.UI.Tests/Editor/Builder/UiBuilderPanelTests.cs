using Gaya.Sdk;
using Microsoft.Extensions.DependencyInjection;

namespace Turian.Tests;

/// <summary>Draws the builder panel headlessly in every state to catch layout and pass-order mistakes, and checks the host contract.</summary>
public sealed class UiBuilderPanelTests : IDisposable
{
    const string Document = """
        <UI>
          <Style src="gone.pss" />
          <VisualElement name="root" style="flex-grow: 1">
            <Label name="title" text="Hello" />
            <Button name="go">Go</Button>
          </VisualElement>
        </UI>
        """;

    readonly BuilderTempDirectory directory = new();
    readonly ServiceProvider services = new ServiceCollection().BuildServiceProvider();

    /// <inheritdoc />
    public void Dispose()
    {
        services.Dispose();
        directory.Dispose();
    }

    static UiDocumentController Controller(bool readOnly = false)
        => new(_ => readOnly) { ExternalCheckInterval = TimeSpan.Zero };

    void Draw(UiBuilderPanel panel, bool focused = true)
    {
        var context = new PanelHeaderContext("ui", "UI Builder", new Rect(0, 0, 1200, 800), focused, services);
        var png = UiImageRenderer.RenderPng(gui =>
        {
            panel.RenderHeader(gui, context);
            panel.Render(gui);
        }, 1200, 800);
        Assert.NotEmpty(png);
    }

    /// <summary>The panel accepts only UI sources and starts without a document.</summary>
    [Fact]
    public void Panel_StartsEmptyAndAcceptsUiSources()
    {
        using var controller = Controller();
        using var panel = new UiBuilderPanel(controller);
        Draw(panel);

        Assert.True(panel.CanOpen("/x/a.ui"));
        Assert.False(panel.CanOpen("/x/a.pss"));
        Assert.Null(panel.DocumentPath);
        Assert.False(panel.IsDirty);
        Assert.False(panel.CanUndo);
        Assert.False(panel.CanRedo);
        Assert.False(panel.TrySave(out var error));
        Assert.NotNull(error);
        panel.Undo();
        panel.Redo();
        panel.Discard();
    }

    /// <summary>Opening, selecting, editing, saving and discarding through the host contract draws every region.</summary>
    [Fact]
    public void Panel_DrawsAnOpenDocumentThroughTheHostContract()
    {
        using var controller = Controller();
        using var panel = new UiBuilderPanel(controller);
        var path = directory.Write("a.ui", Document);

        panel.Open(path);
        Draw(panel);
        Assert.True(panel.HasFocus);
        Draw(panel, focused: false);
        Assert.False(panel.HasFocus);
        Assert.Equal(path, panel.DocumentPath);

        var session = controller.Session!;
        session.Select(session.Tree.Named("title"));
        Draw(panel);
        session.ToggleSelection(session.Tree.Named("go"));
        Draw(panel);

        Assert.True(session.SetAttribute(session.Tree.Named("title"), "text", "Changed"));
        Draw(panel);
        Assert.True(panel.IsDirty);
        Assert.True(panel.CanUndo);
        panel.Undo();
        Assert.True(panel.CanRedo);
        panel.Redo();
        Assert.True(panel.TrySave(out var error));
        Assert.Null(error);
        Assert.False(panel.IsDirty);
        Assert.Contains("Changed", File.ReadAllText(path), StringComparison.Ordinal);

        File.WriteAllText(path, Document.Replace("Hello", "Outside", StringComparison.Ordinal));
        session.SetAttribute(session.Tree.Named("go"), "class", "x");
        Draw(panel);
        Draw(panel);
        Assert.True(session.HasConflict);

        panel.Discard();
        Draw(panel);
        Assert.Null(panel.DocumentPath);
    }

    /// <summary>A read-only document and a malformed one draw their banners and diagnostics.</summary>
    [Fact]
    public void Panel_DrawsReadOnlyAndMalformedDocuments()
    {
        using var locked = Controller(readOnly: true);
        using var readOnlyPanel = new UiBuilderPanel(locked);
        readOnlyPanel.Open(directory.Write("a.ui", Document));
        Draw(readOnlyPanel);
        Assert.True(locked.IsReadOnly);

        using var broken = Controller();
        using var brokenPanel = new UiBuilderPanel(broken);
        brokenPanel.Open(directory.Write("b.ui", "<UI>\n<VisualElement>\n</UI>"));
        Draw(brokenPanel);
        Draw(brokenPanel);
        Assert.NotEmpty(broken.Session!.Diagnostics);
    }
}
