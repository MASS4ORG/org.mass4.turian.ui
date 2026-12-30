namespace Turian.Engine.UI;

/// <summary>
/// Drives one Guinevere <see cref="Gui"/> instance from the engine loop: runs the two-pass
/// build → layout → render cycle into a <see cref="IUiRenderBackend"/> and hands back the frame
/// as an engine <see cref="Texture"/>.
/// </summary>
/// <remarks>
/// One runtime owns one surface and one scale; a world-space panel gets its own. The screen-space compositor does not
/// use it: it draws one <see cref="Gui"/> per scale into a single surface, so each panel keeps its own scale. Fonts are
/// resolved from the system family list for now — loading fonts as project assets is a later step, so icon glyphs from
/// the FontAwesome range do not render yet.
/// </remarks>
public sealed class UiRuntime : IDisposable
{
    readonly IUiRenderBackend backend;
    readonly UiCanvas canvas;
    bool disposed;

    /// <summary>Creates a runtime with an initial surface size.</summary>
    /// <param name="vulkan">The shared Vulkan context.</param>
    /// <param name="width">Initial surface width in pixels, greater than zero.</param>
    /// <param name="height">Initial surface height in pixels, greater than zero.</param>
    /// <param name="backendMode">Render backend to use, or <c>null</c> for the factory default.</param>
    /// <param name="input">
    /// Custom frame handler for world-space panels; otherwise a screen-space handler is created.
    /// </param>
    /// <param name="inputSource">Screen-space input source, or <c>null</c> for neutral input.</param>
    public UiRuntime(
        Vulkan vulkan, int width, int height,
        UiRenderBackendFactory.Mode? backendMode = null,
        IUiFrameInput? input = null,
        IInputSource? inputSource = null)
    {
        ArgumentNullException.ThrowIfNull(vulkan);
        backend = UiRenderBackendFactory.Create(vulkan, width, height, backendMode);
        canvas = new UiCanvas(input, inputSource);
    }

    /// <summary>The Guinevere context, for callers that need to read input/time or set scope values.</summary>
    public Gui Gui => canvas.Gui;

    /// <summary>
    /// The action-driven keyboard/gamepad bridge; bindings may be customized through its action service.
    /// </summary>
    public UiNavigationInput Navigation => canvas.Navigation;

    internal bool Interactive { get; set; } = true;

    /// <summary>The most recently rendered frame, or <c>null</c> before the first <see cref="Render"/>.</summary>
    public Texture? Texture => backend.Texture;

    /// <summary>Current surface size in pixels.</summary>
    public (int Width, int Height) Size => backend.Size;

    /// <summary>
    /// Runs one UI frame and publishes it to <see cref="Texture"/>.
    /// </summary>
    /// <param name="build">
    /// Builds the UI. Invoked twice — once for the layout pass and once for the render pass — so it
    /// must be idempotent, which is the normal immediate-mode contract.
    /// </param>
    /// <param name="width">Surface width in pixels for this frame, greater than zero.</param>
    /// <param name="height">Surface height in pixels for this frame, greater than zero.</param>
    /// <param name="deltaTime">Seconds since the previous frame, for <see cref="Gui"/> animations.</param>
    /// <param name="canvasScale">
    /// Uniform scale applied to the canvas before building, so a layout authored at a reference
    /// resolution fills a differently-sized surface. 1 means no scaling.
    /// </param>
    /// <returns>The rendered frame as a texture.</returns>
    public Texture Render(Action<Gui> build, int width, int height, float deltaTime, float canvasScale = 1f)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentNullException.ThrowIfNull(build);

        backend.Resize(width, height);
        canvas.Begin(width, height, deltaTime, canvasScale, Interactive);
        backend.Render(target => canvas.Draw(target, build));
        canvas.End();
        return backend.Texture!;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        canvas.Navigation.ReleaseTextFocus();
        backend.Dispose();
    }

    // Guinevere divides font sizes by the canvas scale unless the display reports the same factor, so text would
    // keep its pixel size while everything else grows with the reference resolution.
    internal sealed class CanvasDisplay : IDisplayCapability
    {
        public float ScaleFactor { get; private set; } = 1f;

        public Vector2 LogicalSize { get; private set; }

        public Vector2 FramebufferSize { get; private set; }

        public void Update(int width, int height, float scale)
        {
            ScaleFactor = float.IsFinite(scale) && scale > 0f ? scale : 1f;
            FramebufferSize = new Vector2(width, height);
            LogicalSize = FramebufferSize / ScaleFactor;
        }
    }

    // Guinevere reads the screen from the canvas clip, which Skia widens by a pixel on every side, so an element pinned
    // to the right or bottom edge would hang over it.
    internal sealed class SurfaceGui(CanvasDisplay display) : Gui
    {
        public override Rect ScreenRect => new(0, 0, display.LogicalSize.X, display.LogicalSize.Y);
    }
}
