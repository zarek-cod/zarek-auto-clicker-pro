using System.Text.Json.Serialization;
using Zarek.AutoClicker.Core.Models.MultiAction;

namespace Zarek.AutoClicker.Core.Models;

public enum InputKind { Keyboard, Mouse, Wheel }
public enum MouseButton { Left = 1, Right, Middle, X1, X2 }
public enum WheelDirection { Up = 1, Down = 2 }

[Flags]
public enum Modifiers { None = 0, Alt = 1, Control = 2, Shift = 4, Windows = 8 }

public readonly record struct InputBinding(
    InputKind Kind, int Code, int Scan = 0, bool Extended = false, Modifiers Modifiers = Modifiers.None)
{
    public static InputBinding Mouse(MouseButton button) => new(InputKind.Mouse, (int)button);
    public static InputBinding Wheel(WheelDirection direction) => new(InputKind.Wheel, (int)direction);
    public static InputBinding Key(int code, int scan = 0, bool extended = false,
        Modifiers modifiers = Modifiers.None) => new(InputKind.Keyboard, code, scan, extended, modifiers);

    public static InputBinding Emergency { get; } = Key(0x79, 0x44, modifiers: Modifiers.Control | Modifiers.Shift);
    [JsonIgnore]
    public bool IsModifier => Kind == InputKind.Keyboard && ModifierFor(Code) != Modifiers.None;
    [JsonIgnore]
    public bool IsPointer => Kind is InputKind.Mouse or InputKind.Wheel;
    [JsonIgnore]
    public bool IsDiscrete => Kind == InputKind.Wheel;
    public InputBinding WithoutModifiers() => this with { Modifiers = Modifiers.None };

    public bool SameControl(InputBinding other) =>
        Kind == other.Kind && (Kind != InputKind.Keyboard
            ? Code == other.Code
            : Extended == other.Extended && (Code == other.Code ||
                Scan != 0 && Scan == other.Scan && Code is not (0x13 or 0x90) && other.Code is not (0x13 or 0x90)));

    public bool SameShortcut(InputBinding other) =>
        Modifiers == other.Modifiers && (SameControl(other) ||
            Kind == InputKind.Keyboard && other.Kind == InputKind.Keyboard && Code == other.Code);

    public static Modifiers ModifierFor(int code) => code switch
    {
        0x10 or 0xA0 or 0xA1 => Modifiers.Shift,
        0x11 or 0xA2 or 0xA3 => Modifiers.Control,
        0x12 or 0xA4 or 0xA5 => Modifiers.Alt,
        0x5B or 0x5C => Modifiers.Windows,
        _ => Modifiers.None
    };
}

public enum PositionMode { Current, Fixed }
public enum RepeatMode { Continuous, Count, WhilePressed }

public readonly record struct ScreenPoint(int X, int Y);
public sealed record AutomationOptions(
    InputBinding Output, InputBinding Start, InputBinding Stop,
    long IntervalUs, long HoldUs, long DelayUs, long LimitUs,
    bool DoubleClick = false, PositionMode Position = PositionMode.Current,
    ScreenPoint Point = default, bool LockCursor = false,
    RepeatMode Repeat = RepeatMode.Continuous, int Count = 10);

public sealed record Preferences(AutomationOptions Automation, bool MinimizeToTray = true, bool Animations = true,
    bool ListenWhileOpen = false, MultiActionProfile? MultiAction = null, InputBinding? PositionShortcut = null);
public enum EngineState { Idle, Armed, Running, Stopping, Faulted }
public enum StopReason { None, Requested, Emergency, Limit, Completed, Safety, PhysicalConflict }

public sealed record EngineSnapshot(EngineState State, long Actions = 0, long Pulses = 0,
    double MeasuredHz = 0, TimeSpan Elapsed = default, StopReason Reason = StopReason.None, string? Error = null,
    double TargetHz = 0, int? WindowsCode = null, long EventsSent = 0);
