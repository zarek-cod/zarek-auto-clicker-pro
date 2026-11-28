using Zarek.AutoClicker.Core.Models;

namespace Zarek.AutoClicker.Core.Contracts;

public interface ISessionClock : IDisposable
{
    long NowUs { get; }
    void WaitUntil(long deadlineUs, CancellationToken cancellationToken);
}

public interface IInputOutput
{
    void Press(InputBinding input);
    void Release(InputBinding input);
}

public interface ICursorControl
{
    ScreenPoint Position { get; }
    bool Contains(ScreenPoint point);
    void Move(ScreenPoint point);
    IDisposable Confine(ScreenPoint point, Action verifySafety);
}

public interface ISessionSafety
{
    bool Available { get; }
    void Verify();
}
