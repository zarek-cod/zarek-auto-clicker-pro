using Zarek.AutoClicker.Core.Models;

namespace Zarek.AutoClicker.Core.Contracts;

public interface ISessionClock : IDisposable
{
    long NowUs { get; }
    void WaitUntil(long deadlineUs, CancellationToken cancellationToken);
    void WaitUntil(long deadlineUs, CancellationToken cancellationToken, WaitHandle wake) =>
        WaitUntil(deadlineUs, cancellationToken);
}

public interface IInputOutput
{
    void Press(InputBinding input);
    void Release(InputBinding input);
    void Scroll(WheelDirection direction);
}

public sealed class InputAlreadyPressedException() : InvalidOperationException(
    "Suelta la tecla o el botón físico de esta acción antes de iniciarla de nuevo.");

public sealed class NativeOperationException(string message, int windowsCode) : InvalidOperationException(message)
{
    public int WindowsCode { get; } = windowsCode;
}

public interface ICursorControl
{
    ScreenPoint Position { get; }
    bool Contains(ScreenPoint point);
    void Move(ScreenPoint point);
    ICursorConfinement Confine(ScreenPoint point, Action verifySafety);
}

public interface ICursorConfinement : IDisposable
{
    void Verify();
}

public interface ISessionSafety
{
    bool Available { get; }
    void Verify();
}
