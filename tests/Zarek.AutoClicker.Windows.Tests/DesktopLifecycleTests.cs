using Zarek.AutoClicker.Windows.Displays;

namespace Zarek.AutoClicker.Windows.Tests;

[TestClass]
public sealed class DesktopLifecycleTests
{
    [TestMethod]
    [DataRow(0x02B1, 7, DesktopChange.Unavailable)]
    [DataRow(0x02B1, 8, DesktopChange.Available)]
    [DataRow(0x0218, 4, DesktopChange.Unavailable)]
    [DataRow(0x0218, 18, DesktopChange.Available)]
    [DataRow(0x007E, 0, DesktopChange.ConfigurationChanged)]
    [DataRow(0x0051, 0, DesktopChange.ConfigurationChanged)]
    [DataRow(0x000F, 0, DesktopChange.None)]
    public void InterpretsSessionAndDisplayNotifications(int message, int detail, DesktopChange expected) =>
        Assert.AreEqual(expected, DesktopLifecycle.Interpret(message, detail));
}
