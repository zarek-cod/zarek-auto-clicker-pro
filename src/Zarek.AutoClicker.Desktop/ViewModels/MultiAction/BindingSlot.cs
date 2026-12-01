using System;
using System.Threading.Tasks;
using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Desktop.Services;
using Zarek.AutoClicker.Windows.Input.Capture;
using Zarek.AutoClicker.Windows.Input.Hotkeys;

namespace Zarek.AutoClicker.Desktop.ViewModels.MultiAction;

public sealed class BindingSlot : Observable
{
    private readonly Func<InputBinding?> read;
    private readonly Func<bool> editable;
    private readonly Func<InputBinding?, bool> assign;
    private CaptureFeedback feedback;
    private int feedbackVersion;

    internal BindingSlot(SessionController session, SelectionMode mode, Func<InputBinding?> read,
        Func<InputBinding?, bool> assign, Func<bool> editable)
    {
        this.read = read;
        this.editable = editable;
        this.assign = assign;
        Capture = new(() => session.BeginCapture(mode, result => ApplyCaptured(result.Input), SetFeedback), editable);
        Clear = new(() => ApplyCaptured(null), () => editable() && read() is not null);
    }

    public string Label => read() is { } entry ? HotkeyRegistration.Describe(entry) : "Sin asignar";
    public bool Pointer => read()?.IsPointer == true;
    public bool Capturing => feedback == CaptureFeedback.Listening;
    public CaptureFeedback Feedback => feedback;
    public bool CanEdit => editable();
    public Command Capture { get; }
    public Command Clear { get; }

    internal void Refresh()
    {
        Capture.Refresh();
        Clear.Refresh();
        Notify(string.Empty);
    }

    internal void ApplyCaptured(InputBinding? input)
    {
        var version = ++feedbackVersion;
        var accepted = assign(input);
        SetFeedback(!accepted ? CaptureFeedback.Conflict : input is null ? CaptureFeedback.Idle : CaptureFeedback.Assigned);
        if (!accepted)
            _ = ClearConflict(version);
        Refresh();
    }

    private async Task ClearConflict(int version)
    {
        await Task.Delay(TimeSpan.FromSeconds(4));
        if (feedbackVersion == version && feedback == CaptureFeedback.Conflict)
            SetFeedback(CaptureFeedback.Idle);
    }

    internal void SetFeedback(CaptureFeedback value)
    {
        feedback = value;
        Notify(nameof(Feedback));
        Notify(nameof(Capturing));
    }
}
