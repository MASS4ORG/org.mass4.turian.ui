namespace Turian.Engine.UI;

/// <summary>What a <c>Toast</c> element keeps between frames: the queue of notifications that are still showing.</summary>
sealed class ToastState
{
    /// <summary>The queued notifications and their timing; the payload is the text each one shows.</summary>
    public ToastQueue<string> Queue { get; } = new();
}
