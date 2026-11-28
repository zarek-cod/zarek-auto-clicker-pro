using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Core.Validation;
using Zarek.AutoClicker.Storage.Settings;

namespace Zarek.AutoClicker.Core.Tests;

[TestClass]
public sealed class AutomationRulesTests
{
    [TestMethod]
    public void CombinesMicrosecondsWithoutLosingPrecision()
    {
        Assert.IsTrue(AutomationRules.TryCompose(1, 2, 3, 4, 5, out var value));
        Assert.AreEqual(3_723_004_005L, value);
    }

    [DataRow(8761, 0, 0, 0, 0)]
    [DataRow(8760, 0, 0, 0, 1)]
    [DataRow(0, 60, 0, 0, 0)]
    [DataRow(0, 0, -1, 0, 0)]
    [DataRow(0, 0, 0, 1000, 0)]
    [DataRow(0, 0, 0, 0, 1000)]
    [TestMethod]
    public void RejectsOutOfRangeTimeParts(int h, int m, int s, int ms, int us) =>
        Assert.IsFalse(AutomationRules.TryCompose(h, m, s, ms, us, out _));

    [TestMethod]
    public void RejectsTheEmergencyChordAndDuplicateInputs()
    {
        var value = Product.Current.CreateDefaults().Automation;
        Assert.IsNotNull(AutomationRules.ValidateBindings(value with { Start = InputBinding.Emergency }));
        Assert.IsNotNull(AutomationRules.ValidateBindings(value with { Stop = value.Start with { Scan = 0x40 } }));
        Assert.IsNotNull(AutomationRules.ValidateBindings(value with { Output = value.Stop }));
        Assert.IsNotNull(AutomationRules.ValidateBindings(value with { Start = InputBinding.Key(0x7B) }));
        Assert.IsNull(AutomationRules.ValidateBindings(value with { Start = InputBinding.Mouse(MouseButton.X1) }));
    }

    [TestMethod]
    public void DistinguishesEnterFromExtendedEnterButSharesWindowsRegistration()
    {
        var input = InputBinding.Key(0x0D, 0x1C);
        var extended = input with { Extended = true };
        Assert.IsFalse(input.SameControl(extended));
        Assert.IsTrue(input.SameShortcut(extended));
    }

    [TestMethod]
    public void RequiresTimeForBothClicksAndHonorsTheWindowsDoubleClickWindow()
    {
        var defaults = Product.Current.CreateDefaults().Automation;
        var action = defaults with { IntervalUs = 40_000, DoubleClick = true };
        Assert.IsNotNull(AutomationRules.Validate(action));
        Assert.IsNull(AutomationRules.Validate(action with { IntervalUs = 41_000 }));
        Assert.IsNotNull(AutomationRules.Validate(action with { IntervalUs = 60_000 }, 30_000));
        Assert.IsNotNull(AutomationRules.Validate(defaults with { IntervalUs = 4_999, HoldUs = 1_000 }));
    }

    [TestMethod]
    public void RecoversInvalidJsonAndResetsPreferencesInAnIsolatedDirectory()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var store = new PreferencesStore(directory.FullName);
            var preferences = Product.Current.CreateDefaults() with { Animations = false };
            store.Save(preferences);
            Assert.AreEqual(preferences, store.Load().Value);
            File.WriteAllText(store.PathToFile, "texto inválido");
            Assert.IsNotNull(store.Load().Notice);
            Assert.HasCount(1, Directory.GetFiles(directory.FullName, "preferences.invalid-*.json"));
            store.Delete();
            Assert.IsFalse(File.Exists(store.PathToFile));
        }
        finally { if (directory.Exists) directory.Delete(); }
    }

    [TestMethod]
    public void WheelDirectionsAreIndependentAndAHoldRequiresAPressableInput()
    {
        var options = Product.Current.CreateDefaults().Automation;
        var up = InputBinding.Wheel(WheelDirection.Up);
        var down = InputBinding.Wheel(WheelDirection.Down);
        Assert.IsFalse(up.SameControl(down));
        Assert.IsFalse(up.SameControl(InputBinding.Mouse(MouseButton.Left)));
        Assert.IsNull(AutomationRules.Validate(options with { Output = up, Start = down, HoldUs = 0 }));
        Assert.IsNotNull(AutomationRules.ValidateBindings(options with { Output = up, Start = up }));
        Assert.IsNotNull(AutomationRules.ValidateBindings(options with { Start = up, Repeat = RepeatMode.WhilePressed }));
    }

    [TestMethod]
    public void PreviousPreferencesKeepTheirBindingsAndDefaultToForegroundListening()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var store = new PreferencesStore(directory.FullName);
            var original = Product.Current.CreateDefaults();
            store.Save(original);
            var disk = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(store.PathToFile))!;
            disk["version"] = 1;
            disk["preferences"]!.AsObject().Remove("listenWhileOpen");
            File.WriteAllText(store.PathToFile, disk.ToJsonString());
            Assert.AreEqual(original, store.Load().Value);
            store.Save(original with { ListenWhileOpen = true });
            Assert.IsTrue(store.Load().Value.ListenWhileOpen);
        }
        finally { if (directory.Exists) directory.Delete(recursive: true); }
    }
}
