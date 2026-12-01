using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Core.Models.MultiAction;
using Zarek.AutoClicker.Core.Validation.MultiAction;
using Zarek.AutoClicker.Desktop.Services;
using Zarek.AutoClicker.Storage.MultiAction;
using Zarek.AutoClicker.Storage.Settings;
using Zarek.AutoClicker.Windows.Input.Capture;
using Zarek.AutoClicker.Windows.Input.Hotkeys;

namespace Zarek.AutoClicker.Desktop.ViewModels.MultiAction;

public sealed class MultiActionViewModel : Observable
{
    private readonly SessionController session;
    private readonly Action<MultiActionProfile> save;
    private readonly Notifications notices;
    private readonly Func<string, bool> confirm;
    private readonly Func<bool, string?> selectFile;
    private MultiActionProfile profile = MultiActionProfile.Empty;

    internal MultiActionViewModel(SessionController session, MultiActionProfile initial, Action<MultiActionProfile> save,
        Notifications notices, Func<string, bool> confirm, Func<bool, string?> selectFile)
    {
        this.session = session;
        this.save = save;
        this.notices = notices;
        this.confirm = confirm;
        this.selectFile = selectFile;
        StartShortcut = new(session, SelectionMode.Shortcut, () => profile.Start,
            input => Apply(profile with { Start = input }, native: true), () => CanConfigureGlobal);
        StopShortcut = new(session, SelectionMode.Shortcut, () => profile.Stop,
            input => Apply(profile with { Stop = input }, native: true), () => CanConfigureGlobal);
        Add = new(AddCard, () => CanAdd);
        StartAll = new(() => session.StartAllMulti(), () => CanStart);
        StopAll = new(session.StopAllMulti, () => session.MultiBusy);
        Import = new(() => Transfer(export: false), () => !session.Busy && !session.Armed && !session.Capturing);
        Export = new(() => Transfer(export: true), () => Cards.Count > 0 && !session.Capturing);
        session.StateChanged += RefreshCommands;
        session.MultiStatisticsChanged += UpdateMetrics;
        session.ReadMultiError = id => Cards.FirstOrDefault(card => card.Id == id)?.DraftError;
        session.MultiStartFeedback += (id, message, shortcut) =>
            Cards.FirstOrDefault(card => card.Id == id)?.SetStartError(message, shortcut);
        Load(initial);
    }

    public ObservableCollection<ActionCardViewModel> Cards { get; } = [];
    public Command Add { get; }
    public Command StartAll { get; }
    public Command StopAll { get; }
    public Command Import { get; }
    public Command Export { get; }
    public BindingSlot StartShortcut { get; }
    public BindingSlot StopShortcut { get; }
    public int Configured => Cards.Count;
    public bool Empty => Cards.Count == 0;
    public int Enabled => profile.Actions.Count(action => action.Enabled);
    public int Active => session.MultiSnapshot.Actions.Count(action => action.Active);
    public long Pulses => session.MultiSnapshot.Actions.Sum(action => action.Pulses);
    public string Target => $"{profile.Actions.Where(action => action.Enabled && action.Output.HasValue).Sum(action => 1_000_000d / action.IntervalUs):0.00} Hz";
    public string Measured => $"{session.MultiSnapshot.Actions.Where(action => !session.MultiBusy || action.Active).Sum(action => action.MeasuredHz):0.00} Hz";
    public string State => session.MultiSnapshot.State switch
    {
        EngineState.Armed => "En espera",
        EngineState.Running => "En ejecución",
        EngineState.Stopping => "Deteniendo",
        EngineState.Faulted => "Error",
        _ => "Detenido"
    };
    public bool CanAdd => Cards.Count < MultiActionRules.MaximumActions && !session.SingleBusy;
    public bool CanConfigureGlobal => !session.Armed && !session.Busy;

    private bool CanStart => !session.SingleBusy && !session.Capturing &&
        Cards.Any(card => card.Enabled && !card.Running);

    internal void Load(MultiActionProfile source)
    {
        profile = source;
        Cards.Clear();
        foreach (var definition in source.Actions)
            Cards.Add(new(this, session, definition));
        session.SetMultiProfile(source);
        Reindex();
        UpdateMetrics();
        Notify(string.Empty);
    }

    private void AddCard() => AddDefinition(new(Guid.NewGuid(), $"Acción {Cards.Count + 1:00}"));

    internal void Duplicate(ActionCardViewModel card)
    {
        var copy = card.Stored;
        AddDefinition(copy with { Id = Guid.NewGuid(), Name = $"{copy.Name[..Math.Min(copy.Name.Length, 57)]} copia",
            Enabled = false, Output = null, Start = null, Stop = null,
            Repeat = copy.Repeat == RepeatMode.WhilePressed ? RepeatMode.Continuous : copy.Repeat });
    }

    private void AddDefinition(MultiActionDefinition value)
    {
        if (!CanAdd || !Apply(profile with { Actions = [.. profile.Actions, value] }, native: false))
            return;
        Cards.Add(new(this, session, value));
        Reindex();
        Notify(string.Empty);
    }

    internal void Remove(ActionCardViewModel card)
    {
        if (!card.CanEdit || !confirm($"¿Eliminar {card.Name}?"))
            return;
        if (!Apply(profile with { Actions = profile.Actions.Where(action => action.Id != card.Id).ToArray() }, native: false))
            return;
        Cards.Remove(card);
        Reindex();
        Notify(string.Empty);
    }

    internal void Move(ActionCardViewModel card, int shift)
    {
        var from = Cards.IndexOf(card);
        var to = from + shift;
        if (from < 0 || to < 0 || to >= Cards.Count) return;
        Cards.Move(from, to);
        Apply(profile with { Actions = Cards.Select(item => item.Stored).ToArray() }, native: false);
        Reindex();
    }

    private void Reindex()
    {
        for (var i = 0; i < Cards.Count; i++)
            Cards[i].SetNumber(i + 1);
        RefreshCommands();
    }

    internal string? TryCommit(MultiActionDefinition value, bool native)
    {
        var current = profile.Actions.FirstOrDefault(item => item.Id == value.Id);
        if (current is null || session.MultiActive(value.Id))
            return "Detén esta acción antes de cambiarla.";
        if (current == value)
            return null;
        var next = profile with { Actions = profile.Actions.Select(item => item.Id == value.Id ? value : item).ToArray() };
        var error = session.CheckMulti(next, native: false) ??
            (native ? CheckChangedShortcuts(current.Start, value.Start, current.Stop, value.Stop) : null);
        if (error is null)
            Commit(next);
        return error;
    }

    private bool Apply(MultiActionProfile value, bool native)
    {
        if ((session.CheckMulti(value, native: false) ??
            (native ? CheckChangedShortcuts(profile.Start, value.Start, profile.Stop, value.Stop) : null)) is { } error)
        {
            Report(error);
            return false;
        }
        Commit(value);
        return true;
    }

    private string? CheckChangedShortcuts(InputBinding? oldStart, InputBinding? start, InputBinding? oldStop, InputBinding? stop) =>
        (start != oldStart && start is { } launch ? session.ProbeShortcut(launch) : null) ??
        (stop != oldStop && stop is { } end ? session.ProbeShortcut(end) : null);

    private void Commit(MultiActionProfile value)
    {
        profile = value;
        session.SetMultiProfile(value);
        save(value);
        Notify(nameof(Enabled));
        Notify(nameof(Target));
    }

    internal void Report(string message) => notices.Show(message);
    internal void DraftChanged() => StartAll.Refresh();

    private void Transfer(bool export)
    {
        var file = selectFile(export);
        if (file is null) return;
        var single = session.SingleConfiguration?.Invoke() ?? Product.Current.CreateDefaults().Automation;
        try
        {
            if (export)
            {
                MultiActionFile.Export(file, profile, single, HotkeyRegistration.DoubleClickWindowUs);
                Report("Configuración de Multiacción exportada.");
            }
            else
            {
                var imported = MultiActionFile.Import(file, single, HotkeyRegistration.DoubleClickWindowUs);
                if (Cards.Count > 0 && !confirm("¿Reemplazar las tarjetas actuales de Multiacción por el archivo?"))
                    return;
                Load(imported);
                save(imported);
                Report("Configuración importada. Todas las acciones están detenidas.");
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            Report(error is JsonException ? error.Message : "No se pudo acceder al archivo de Multiacción.");
        }
    }

    private void UpdateMetrics()
    {
        var records = session.MultiSnapshot.Actions.ToDictionary(metric => metric.Id);
        foreach (var card in Cards)
        {
            records.TryGetValue(card.Id, out var metric);
            card.UpdateMetrics(metric);
            if (card.Running != session.MultiActive(card.Id)) card.RefreshControls();
        }
        Notify(nameof(Active));
        Notify(nameof(Pulses));
        Notify(nameof(Measured));
        Notify(nameof(State));
        StartAll.Refresh();
    }

    internal void RefreshCommands()
    {
        Add.Refresh(); StartAll.Refresh(); StopAll.Refresh(); Import.Refresh(); Export.Refresh();
        StartShortcut.Refresh(); StopShortcut.Refresh();
        foreach (var card in Cards) card.RefreshControls();
    }
}
