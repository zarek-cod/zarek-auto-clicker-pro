using System;
using System.Drawing;
using Forms = System.Windows.Forms;
using Zarek.AutoClicker.Storage.Settings;

namespace Zarek.AutoClicker.Desktop.Services.Tray;

internal sealed class TrayService : IDisposable
{
    private readonly Forms.NotifyIcon icon;
    private readonly Forms.ToolStripMenuItem stop;
    private readonly Icon? customIcon;

    public TrayService(Action show, Action halt, Action close)
    {
        try
        {
            var file = Product.Current.Branding.Icon;
            using var resource = Branding.OpenAsset(file);
            if (resource is not null)
            {
                using var original = new Icon(resource, Forms.SystemInformation.SmallIconSize);
                customIcon = (Icon)original.Clone();
            }
        }
        catch (Exception ex) when (ex is System.IO.IOException or ArgumentException) { }

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Abrir", null, (_, _) => show());
        stop = new Forms.ToolStripMenuItem("Detener", null, (_, _) => halt());
        menu.Items.Add(stop);
        menu.Items.Add("Salir", null, (_, _) => close());
        icon = new Forms.NotifyIcon { Icon = customIcon ?? SystemIcons.Application, ContextMenuStrip = menu };
        icon.DoubleClick += (_, _) => show();
    }

    public void Set(bool visible, bool busy, string state)
    {
        stop.Enabled = busy;
        icon.Text = $"{Product.Current.ProductName} · {state}";
        icon.Visible = visible;
    }

    public void Dispose()
    {
        icon.Visible = false;
        icon.ContextMenuStrip?.Dispose();
        icon.Dispose();
        customIcon?.Dispose();
    }
}
