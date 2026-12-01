using System;
using System.Collections.Generic;
using System.Linq;
using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Core.Models.MultiAction;
using Zarek.AutoClicker.Windows.Input.Capture;

namespace Zarek.AutoClicker.Desktop.Services;

internal sealed class MultiActionShortcuts
{
    internal readonly record struct Gesture(Guid? ActionId, bool Starts, InputBinding Binding);
    private Gesture[] gestures = [];
    private readonly Dictionary<Guid, InputBinding> held = [];

    public void Configure(MultiActionProfile profile)
    {
        var list = new List<Gesture>();
        if (profile.Start is { } globalStart) list.Add(new(null, true, globalStart));
        if (profile.Stop is { } globalStop) list.Add(new(null, false, globalStop));
        foreach (var action in profile.Actions)
        {
            if (action.Start is { } start) list.Add(new(action.Id, true, start));
            if (action.Stop is { } stop) list.Add(new(action.Id, false, stop));
        }
        gestures = list.ToArray();
    }

    public bool Tracks(InputBinding control)
    {
        foreach (var gesture in gestures)
            if (gesture.Binding.SameControl(control))
                return true;
        return false;
    }

    public Gesture? Find(PhysicalEvent input)
    {
        if (input.Down && !input.Repeated)
            foreach (var gesture in gestures)
                if (gesture.Binding.Modifiers == input.Modifiers && gesture.Binding.SameControl(input.Control))
                    return gesture;
        return null;
    }

    public void Hold(Guid id, InputBinding binding) => held[id] = binding;
    public void Clear() => held.Clear();

    public void Release(PhysicalEvent input, Action<Guid> stop)
    {
        if (held.Count == 0 || input.Down && !input.Control.IsModifier)
            return;
        foreach (var (id, binding) in held.ToArray())
            if (!input.Down && binding.SameControl(input.Control) ||
                input.Control.IsModifier && binding.Modifiers != input.Modifiers)
            {
                held.Remove(id);
                stop(id);
            }
    }
}
