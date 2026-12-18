using InputVisualizer.Core.Models;
using InputVisualizer.Core.State;

namespace InputVisualizer.Core.Abstractions;

/// <summary>Lists game controllers and streams the input of one of them.</summary>
public interface IInputService : IDisposable
{
    /// <summary>Raised (on the UI thread) when controllers are plugged or unplugged. Bursts are not debounced here.</summary>
    event EventHandler? DevicesChanged;

    /// <summary>Starts listening. Input is delivered as messages to <paramref name="windowHandle"/>.</summary>
    void Start(IntPtr windowHandle);

    /// <summary>Feeds a window message to the service. Returns nothing: the message must still reach the default handler.</summary>
    void OnWindowMessage(int message, IntPtr wParam, IntPtr lParam);

    IReadOnlyList<ControllerInfo> GetControllers();

    /// <summary>Starts recording the input of <paramref name="controller"/>. Disposing the session stops it.</summary>
    IControllerSession Open(ControllerInfo controller);
}

/// <summary>Live input of one controller.</summary>
public interface IControllerSession : IDisposable
{
    ControllerInfo Controller { get; }
    ControllerState State { get; }

    /// <summary>False after the controller was unplugged; the state then keeps its last values.</summary>
    bool IsConnected { get; }
}
