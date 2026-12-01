using System;
using System.Linq;
using System.Text;
using System.Windows;
using System.Runtime.InteropServices;
using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Desktop.Services;
using Zarek.AutoClicker.Windows.Input.Hotkeys;

namespace Zarek.AutoClicker.Desktop.ViewModels.Diagnostics;

public sealed class DiagnosticViewModel : Observable
{
    private readonly SessionController session;
    private readonly Notifications notices;
    private readonly Func<string> listening;
    private string report = "Pulsa Actualizar para consultar el estado actual.";

    internal DiagnosticViewModel(SessionController session, Notifications notices, Func<string> listening)
    {
        this.session = session;
        this.notices = notices;
        this.listening = listening;
        Refresh = new(RefreshReport);
        Copy = new(() =>
        {
            RefreshReport();
            try { Clipboard.SetText(Report); notices.Show("Diagnóstico copiado."); }
            catch (ExternalException) { notices.Show("Windows no permitió copiar el diagnóstico."); }
        });
    }

    public Command Refresh { get; }
    public Command Copy { get; }
    public string Report { get => report; private set { report = value; Notify(); } }

    private void RefreshReport()
    {
        var text = new StringBuilder();
        var state = session.Snapshot;
        text.AppendLine($"Motor: {StateLabel(state.State)}");
        text.AppendLine($"Escucha: {listening()}");
        text.AppendLine($"Parada de emergencia: {(session.EmergencyReady ? "reservada" : "sin reservar")}");
        text.AppendLine($"Última detención de sesión: {ReasonLabel(state.Reason)}");
        text.AppendLine($"Acciones completadas: {state.Actions:N0} · Pulsaciones: {state.Pulses:N0} · Eventos enviados: {state.EventsSent:N0}");
        try
        {
            var cursor = session.ReadCursorPosition();
            var region = session.ReadCursorRegion();
            text.AppendLine($"Cursor físico: X {cursor.X}, Y {cursor.Y}");
            text.AppendLine(region.Restricted
                ? $"Restricción observada: X {region.Left}–{region.Right - 1}, Y {region.Top}–{region.Bottom - 1}"
                : "Restricción observada: todo el escritorio virtual");
        }
        catch (InvalidOperationException error) { text.AppendLine(error.Message); }

        if (session.SingleConfiguration?.Invoke() is { } single)
        {
            text.AppendLine();
            text.AppendLine($"Autoclicker · {Timing(single.IntervalUs, single.Output.IsDiscrete ? 0 : single.HoldUs, single.LimitUs)}");
            Shortcut(text, "Iniciar", single.Start);
            Shortcut(text, "Detener", single.Stop);
        }

        var multi = session.MultiConfiguration;
        var measured = session.MultiSnapshot.Actions.ToDictionary(action => action.Id);
        text.AppendLine();
        text.AppendLine("Multiacción");
        Shortcut(text, "Iniciar todas", multi.Start);
        Shortcut(text, "Detener todas", multi.Stop);
        for (var i = 0; i < multi.Actions.Count; i++)
        {
            var action = multi.Actions[i];
            measured.TryGetValue(action.Id, out var item);
            var duration = action.Output?.IsDiscrete == true ? 0 : action.HoldUs;
            text.AppendLine($"Tarjeta {i + 1:00} · {Timing(item?.IntervalUs ?? action.IntervalUs, item?.HoldUs ?? duration, item?.LimitUs ?? action.LimitUs)}");
            if (item is not null)
            {
                text.AppendLine($"  Acciones {item.Completed:N0} · Pulsaciones {item.Pulses:N0} · Eventos {item.EventsSent:N0} · {ReasonLabel(item.Reason)}");
                if (item.WindowsCode is { } code) text.AppendLine($"  Windows {code}");
            }
            Shortcut(text, "Iniciar", action.Start);
            Shortcut(text, "Detener", action.Stop);
        }
        text.AppendLine();
        text.AppendLine($"Último código de Windows: {session.LastWindowsCode?.ToString() ?? "sin error registrado"}");
        Report = text.ToString();
    }

    private void Shortcut(StringBuilder text, string label, InputBinding? binding)
    {
        if (binding is not { } entry) return;
        var status = entry.IsPointer ? "observación de ratón" : session.InspectShortcut(entry) ?? "disponible";
        text.AppendLine($"  {label} · {HotkeyRegistration.Describe(entry)} · {status}");
    }

    private static string Timing(long interval, long hold, long limit) =>
        $"intervalo {interval:N0} µs · pulsación {hold:N0} µs · {(limit == 0 ? "sin límite" : $"límite {limit:N0} µs")}";

    private static string StateLabel(EngineState value) => value switch
    {
        EngineState.Armed => "Esperando", EngineState.Running => "En ejecución",
        EngineState.Stopping => "Deteniendo", EngineState.Faulted => "Error", _ => "Detenido"
    };

    private static string ReasonLabel(StopReason value) => value switch
    {
        StopReason.Requested => "Detención solicitada", StopReason.Emergency => "Parada de emergencia",
        StopReason.Limit => "Límite de tiempo", StopReason.Completed => "Repeticiones completadas",
        StopReason.Safety => "Parada de seguridad", StopReason.PhysicalConflict => "Conflicto físico",
        _ => "Sin detención registrada"
    };
}
