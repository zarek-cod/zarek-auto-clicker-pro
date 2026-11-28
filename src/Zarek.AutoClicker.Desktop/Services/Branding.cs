using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Zarek.AutoClicker.Storage.Settings;

namespace Zarek.AutoClicker.Desktop.Services;

internal static class Branding
{
    public static ImageSource? Logo => Load(Product.Current.Branding.Logo);
    public static ImageSource? Icon => Load(Product.Current.Branding.Icon);

    public static Stream? OpenAsset(string file)
    {
        if (file != Path.GetFileName(file))
            return null;
        var assembly = typeof(Branding).Assembly.GetName().Name;
        var uri = new Uri($"pack://application:,,,/{assembly};component/Resources/Assets/Branding/{Uri.EscapeDataString(file)}");
        try { return Application.GetResourceStream(uri)?.Stream; }
        catch (IOException) { return null; }
    }

    private static ImageSource? Load(string file)
    {
        try
        {
            using var resource = OpenAsset(file);
            if (resource is null)
                return null;
            var bitmap = BitmapFrame.Create(resource, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception ex) when (ex is IOException or FileFormatException or NotSupportedException) { return null; }
    }
}
