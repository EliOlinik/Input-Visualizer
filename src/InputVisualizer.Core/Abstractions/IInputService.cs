using InputVisualizer.Core.Models;
using InputVisualizer.Core.State;

namespace InputVisualizer.Core.Abstractions;

/// <summary>Lists game controllers and streams the input of one of them.</summary>
public interface IInputService : IDisposable
{
    /// <summary>
    /// Raised when controllers are plugged or unplugged, on the thread that called <see cref="Start"/> (the UI
    /// thread). Bursts are not debounced here.
    /// </summary>
    event EventHandler? DevicesChanged;

    /// <summary>
    /// Starts listening. Call from the UI thread. Input is received on a thread of the service's own, so a busy
    /// UI thread cannot delay or drop it.
    /// </summary>
    void Start();

    IReadOnlyList<ControllerInfo> GetControllers();

    /// <summary>Starts recording the input of <paramref name="controller"/>. Disposing the session stops it.</summary>
    IControllerSession Open(ControllerInfo controller);
}

/// <summary>Live input of one controller.</summary>
public interface IControllerSession : IDisposable
{
    ControllerInfo Controller { get; }

    /// <summary>Written by the input thread; read it with <see cref="ControllerState.CopyTo"/>.</summary>
    ControllerState State { get; }

    /// <summary>False after the controller was unplugged; the state then keeps its last values.</summary>
    bool IsConnected { get; }
}
