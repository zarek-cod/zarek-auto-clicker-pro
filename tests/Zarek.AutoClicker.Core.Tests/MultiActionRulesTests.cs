using System.Text.Json;
using System.Text.Json.Nodes;
using Zarek.AutoClicker.Core.Models;
using Zarek.AutoClicker.Core.Models.MultiAction;
using Zarek.AutoClicker.Core.Validation.MultiAction;
using Zarek.AutoClicker.Storage.MultiAction;
using Zarek.AutoClicker.Storage.Settings;
using Zarek.AutoClicker.Storage.Diagnostics;

namespace Zarek.AutoClicker.Core.Tests;

[TestClass]
public sealed class MultiActionRulesTests
{
    private static MultiActionDefinition Action(string name, InputBinding input) => new(Guid.NewGuid(), name, Output: input);

    [TestMethod]
    public void V3PreferencesPreserveOneMicrosecondAndUnlimitedActionsAndSaveThePickerShortcut()
    {
        var directory = Directory.CreateTempSubdirectory("zarek-v3-");
        try
        {
            var store = new PreferencesStore(directory.FullName);
            var positive = Action("Finita", InputBinding.Mouse(MouseButton.Left)) with { IntervalUs = 9_001, LimitUs = 1 };
            var unlimited = Action("Ilimitada", InputBinding.Key(0x43));
            store.Save(Product.Current.CreateDefaults() with { MultiAction = new([positive, unlimited]) });
            var json = JsonNode.Parse(File.ReadAllText(store.PathToFile))!;
            json["version"] = 3;
            json["preferences"]!.AsObject().Remove("positionShortcut");
            File.WriteAllText(store.PathToFile, json.ToJsonString());
            var (migrated, notice) = store.Load();
            Assert.IsNull(notice);
            Assert.IsNull(migrated.PositionShortcut);
            CollectionAssert.AreEqual(new[] { positive, unlimited }, migrated.MultiAction!.Actions.ToArray());
            var chord = InputBinding.Key(0x75, modifiers: Modifiers.Alt);
            store.Save(migrated with { PositionShortcut = chord });
            Assert.AreEqual(chord, store.Load().Value.PositionShortcut);
        }
        finally { directory.Delete(recursive: true); }
    }

    [TestMethod]
    public void KeepsOnlyTwoBoundedDiagnosticFiles()
    {
        var directory = Directory.CreateTempSubdirectory("zarek-log-");
        try
        {
            var log = new DiagnosticLog(directory.FullName);
            for (var i = 0; i < 3000; i++)
                log.Record("Comprobación de atajo", 1409);
            var files = directory.GetFiles("*.log");
            Assert.HasCount(2, files);
            Assert.IsTrue(files.All(file => file.Length <= 64 * 1024));
            StringAssert.Contains(File.ReadAllText(Path.Combine(directory.FullName, DiagnosticLog.FileName)), "Windows 1409");
        }
        finally { directory.Delete(recursive: true); }
    }

    [TestMethod]
    public void DistinguishesShortIntervalsFromAConflictingHoldOrDoubleClick()
    {
        var mouse = Action("Ratón", InputBinding.Mouse(MouseButton.Left)) with { IntervalUs = 8_000, HoldUs = 8_000 };
        Assert.IsNull(MultiActionRules.Validate(new([mouse])));
        StringAssert.Contains(MultiActionRules.Validate(new([mouse with { HoldUs = 9_000 }]))!, "supera el intervalo");
        StringAssert.Contains(MultiActionRules.Validate(new([mouse with { DoubleClick = true }]))!, "clic doble");
        Assert.IsNull(MultiActionRules.Validate(new([mouse with { IntervalUs = 41_000, DoubleClick = true }])));
    }

    [TestMethod]
    public void RejectsPhysicalAliasesEvenWhenTheOriginalIsDisabled()
    {
        var first = Action("Original", InputBinding.Key(0x42, 0x30)) with { Enabled = false };
        var second = Action("Nueva", InputBinding.Key(0x43, 0x30));
        StringAssert.Contains(MultiActionRules.Validate(new([first, second]))!, "Original");
        Assert.IsNull(MultiActionRules.Validate(new([first, second with { Output = InputBinding.Key(0x43, 0x30, true) }])));
        var mouse = InputBinding.Mouse(MouseButton.X1);
        StringAssert.Contains(MultiActionRules.Validate(new([first with { Output = mouse }, second with { Output = mouse }]))!, "Original");
    }

    [TestMethod]
    public void DetectsConflictsWithAllShortcutScopesAndEmergency()
    {
        var first = Action("Original", InputBinding.Key(0x42));
        StringAssert.Contains(MultiActionRules.Validate(new([first], Start: first.Output))!, "Iniciar todas");
        var other = Action("Otra", InputBinding.Mouse(MouseButton.Right)) with { Stop = first.Output };
        StringAssert.Contains(MultiActionRules.Validate(new([first, other]))!, "Otra");
        StringAssert.Contains(MultiActionRules.Validate(new([first], Stop: InputBinding.Emergency))!, "emergencia");
        StringAssert.Contains(MultiActionRules.Validate(new([first with { Output = InputBinding.Key(0x79, extended: true) }]))!, "emergencia");
        var single = Product.Current.CreateDefaults().Automation;
        StringAssert.Contains(MultiActionRules.Validate(new([first with { Output = single.Start }]), single)!, "Autoclicker");
    }

    [TestMethod]
    public void ChecksRatePointerConfinementAndPressableShortcuts()
    {
        var a = Action("Punto A", InputBinding.Mouse(MouseButton.Left)) with
            { LockCursor = true, Position = PositionMode.Fixed, Point = new(-817, 200) };
        var b = a with { Id = Guid.NewGuid(), Name = "Punto B", Output = InputBinding.Mouse(MouseButton.Right) };
        Assert.IsNull(MultiActionRules.ValidateRun([a, b]));
        Assert.IsNotNull(MultiActionRules.ValidateRun([a, b with { Point = new(25, 200) }]));
        Assert.IsNotNull(MultiActionRules.ValidateRun([a, b with { LockCursor = false, Position = PositionMode.Current }]));
        var quick = Enumerable.Range(0x41, 3).Select(k => Action("Tecla", InputBinding.Key(k)) with { IntervalUs = 5_000, HoldUs = 1_000 });
        Assert.IsNotNull(MultiActionRules.ValidateRun(quick));
        Assert.IsNotNull(MultiActionRules.Validate(new([b with { Repeat = RepeatMode.WhilePressed, Start = InputBinding.Wheel(WheelDirection.Down) }])));
    }

    [TestMethod]
    public void MigratesVersionTwoAndRecoversOnlyInvalidMultiActionData()
    {
        var directory = Directory.CreateTempSubdirectory("zarek-tests-");
        try
        {
            var store = new PreferencesStore(directory.FullName);
            var original = Product.Current.CreateDefaults() with { ListenWhileOpen = true };
            original = original with { Automation = original.Automation with { IntervalUs = 295_000 } };
            store.Save(original);
            var json = JsonNode.Parse(File.ReadAllText(store.PathToFile))!;
            json["version"] = 2;
            json["preferences"]!.AsObject().Remove("multiAction");
            File.WriteAllText(store.PathToFile, json.ToJsonString());
            Assert.AreEqual(original, store.Load().Value);
            json["version"] = 3;
            json["preferences"]!["multiAction"] = "inválido";
            File.WriteAllText(store.PathToFile, json.ToJsonString());
            var (recovered, notice) = store.Load();
            Assert.AreEqual(original, recovered);
            Assert.IsNotNull(notice);
            Assert.HasCount(1, directory.GetFiles("preferences.invalid-*.json"));
            Assert.IsNull(store.Load().Notice);
        }
        finally { directory.Delete(recursive: true); }
    }

    [TestMethod]
    public void RoundTripsActionsAndRejectsDuplicateImports()
    {
        var directory = Directory.CreateTempSubdirectory("zarek-tests-");
        try
        {
            var single = Product.Current.CreateDefaults().Automation;
            var first = Action("Uno", InputBinding.Key(0x42)) with { DelayUs = 123_456, Enabled = false };
            var second = Action("Dos", InputBinding.Wheel(WheelDirection.Up)) with { Position = PositionMode.Fixed, Point = new(-1200, 30) };
            var profile = new MultiActionProfile([first, second], Stop: InputBinding.Key(0x72));
            var path = Path.Combine(directory.FullName, "perfil.json");
            MultiActionFile.Export(path, profile, single, 500_000);
            var imported = MultiActionFile.Import(path, single, 500_000);
            Assert.AreEqual(profile.Stop, imported.Stop);
            CollectionAssert.AreEqual(profile.Actions.ToArray(), imported.Actions.ToArray());
            var json = JsonNode.Parse(File.ReadAllText(path))!;
            var actions = json["profile"]!["actions"]!;
            actions[1]!["output"] = actions[0]!["output"]!.DeepClone();
            actions[1]!["position"] = 0;
            File.WriteAllText(path, json.ToJsonString());
            Assert.ThrowsExactly<JsonException>(() => MultiActionFile.Import(path, single, 500_000));
        }
        finally { directory.Delete(recursive: true); }
    }
}
