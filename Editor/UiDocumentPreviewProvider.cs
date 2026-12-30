using System.Linq;
using System.Runtime.InteropServices;
using Silk.NET.Vulkan;

namespace Turian.Editor.UI;

/// <summary>
/// Shows a <c>.ui</c> document as its thumbnail and Inspector preview: the runtime renderer's picture of the saved
/// file,
/// with no data bound, or its first template when it holds nothing else. The picture is kept until the document, a
/// style
/// sheet or a referenced document changes.
/// </summary>
[AssetPreview(typeof(UiDocumentAsset))]
public sealed class UiDocumentPreviewProvider : ITexturePreviewProvider
{
    const int Width = 1280;
    const int Height = 720;

    // Static because the preview catalog drops providers without disposing them.
    // shortcut: entries live until the scripts reload, and a changed image or font file alone is not noticed; bound the
    // cache and stamp those files if either shows up in use.
    static readonly Dictionary<string, Entry> Cache = new(StringComparer.Ordinal);

    /// <summary>How long a cached picture is shown before its style sheets and references are checked again.</summary>
    internal TimeSpan PollInterval { get; init; } = TimeSpan.FromMilliseconds(500);

    /// <inheritdoc />
    public Texture? GetPreviewTexture(Asset asset, Vulkan vulkan, AssetDatabase assets)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(vulkan);
        ArgumentNullException.ThrowIfNull(assets);

        var path = assets.TryGetAsset(asset.Id, out var record) && record is not null
            ? Path.GetFullPath(record.SourceRelativePath, record.ProjectRootPath)
            : asset.RelativePath;
        if (string.IsNullOrEmpty(path) || RenderImage(path, assets) is not { } image)
        {
            return null;
        }

        var entry = Cache[Path.GetFullPath(path)];
        if (!ReferenceEquals(entry.Uploaded, image))
        {
            if (entry.Texture is not null)
            {
                _ = vulkan.Vk.DeviceWaitIdle(vulkan.Device.VkDevice);
                entry.Texture.Dispose();
            }

            entry.Texture = Upload(vulkan, image);
            entry.Uploaded = image;
        }

        return entry.Texture;
    }

    /// <summary>
    /// The 16:9 picture of a document file, rendered only when something it draws from changed. It needs no graphics
    /// device; the cache owns the image.
    /// </summary>
    /// <param name="path">The <c>.ui</c> file.</param>
    /// <param name="database">Resolves <c>asset://</c> and project paths, or null for plain files.</param>
    /// <returns>The picture, or null when the file cannot be read or does not parse.</returns>
    internal SKImage? RenderImage(string path, AssetDatabase? database)
    {
        path = Path.GetFullPath(path);
        if (!Cache.TryGetValue(path, out var entry))
        {
            Cache[path] = entry = new Entry();
        }

        try
        {
            var file = new FileInfo(path);
            if (!file.Exists)
            {
                entry.Forget();
                return null;
            }

            var stamp = (file.LastWriteTimeUtc, file.Length);
            if (entry.Preview is null || entry.Stamp != stamp)
            {
                entry.Forget();
                var preview = new UiPreviewSession(UiBuilderSession.Open(path), database)
                {
                    SheetPollInterval = PollInterval,
                };
                preview.Resize(Width, Height);
                preview.SetScaling(UiPreviewScaling.Expand, 1920, 1080);
                (entry.Preview, entry.Stamp) = (preview, stamp);
            }

            if (entry.Preview.Update())
            {
                ShowTemplate(entry.Preview);
            }

            return entry.Preview.Image;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Logger.LogWarning(exception, "Cannot preview the UI document {Path}", path);
            entry.Forget();
            return null;
        }
    }

    // A library of templates draws nothing itself, so its first template fills the picture instead.
    static void ShowTemplate(UiPreviewSession preview)
    {
        var children = preview.Outline.Root?.Children ?? [];
        if (preview.Isolated is not null || !children.All(static child => child.Source is { } source && !UiStructure.IsVisual(source))
            || children.FirstOrDefault(static child => child.Tag == "Template") is not { Children: [var content, ..] } template)
        {
            return;
        }

        preview.Isolated = template.Id;
        preview.Update();
        if (preview.RectOf(content.Id) is { } rect)
        {
            var width = Math.Max(rect.W, rect.H * Width / Height) * 1.1f;
            preview.SetScaling(UiPreviewScaling.Expand, (int)width, (int)(width * Height / Width));
            preview.Update();
        }
    }

    static Texture Upload(Vulkan vulkan, SKImage image)
    {
        var info = new SKImageInfo(image.Width, image.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        var rgba = new byte[info.BytesSize];
        var pinned = GCHandle.Alloc(rgba, GCHandleType.Pinned);
        try
        {
            if (!image.ReadPixels(info, pinned.AddrOfPinnedObject(), info.RowBytes, 0, 0))
            {
                throw new InvalidOperationException("The preview pixels cannot be read.");
            }
        }
        finally
        {
            pinned.Free();
        }

        return new Texture(vulkan, (uint)image.Width, (uint)image.Height, rgba, isSrgb: true, generateMips: true,
            SamplerAddressMode.ClampToEdge);
    }

    sealed class Entry
    {
        public (DateTime Written, long Length) Stamp;
        public UiPreviewSession? Preview;
        public SKImage? Uploaded;
        public Texture? Texture;

        // The texture stays until a new picture replaces it, because releasing it needs the device.
        public void Forget()
        {
            Preview?.Dispose();
            Preview = null;
        }
    }
}
