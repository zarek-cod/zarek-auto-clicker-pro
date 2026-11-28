using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Zarek.AutoClicker.Desktop.Services;

namespace Zarek.AutoClicker.Desktop.Controls.KeyCapture;

public partial class KeyCapture : UserControl
{
    public KeyCapture() => InitializeComponent();
    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(nameof(Label), typeof(string), typeof(KeyCapture));
    public static readonly DependencyProperty AssignedProperty = DependencyProperty.Register(nameof(Assigned), typeof(string), typeof(KeyCapture));
    public static readonly DependencyProperty IsMouseProperty = DependencyProperty.Register(nameof(IsMouse), typeof(bool), typeof(KeyCapture));
    public static readonly DependencyProperty CapturingProperty = DependencyProperty.Register(nameof(Capturing), typeof(bool), typeof(KeyCapture));
    public static readonly DependencyProperty FeedbackProperty = DependencyProperty.Register(nameof(Feedback), typeof(CaptureFeedback), typeof(KeyCapture));
    public static readonly DependencyProperty CaptureCommandProperty = DependencyProperty.Register(nameof(CaptureCommand), typeof(ICommand), typeof(KeyCapture));

    public string Label { get => (string)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public string Assigned { get => (string)GetValue(AssignedProperty); set => SetValue(AssignedProperty, value); }
    public bool IsMouse { get => (bool)GetValue(IsMouseProperty); set => SetValue(IsMouseProperty, value); }
    public bool Capturing { get => (bool)GetValue(CapturingProperty); set => SetValue(CapturingProperty, value); }
    public CaptureFeedback Feedback { get => (CaptureFeedback)GetValue(FeedbackProperty); set => SetValue(FeedbackProperty, value); }
    public ICommand CaptureCommand { get => (ICommand)GetValue(CaptureCommandProperty); set => SetValue(CaptureCommandProperty, value); }
}
