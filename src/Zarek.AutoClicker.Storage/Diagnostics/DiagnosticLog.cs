using System.Text;

namespace Zarek.AutoClicker.Storage.Diagnostics;

public sealed class DiagnosticLog(string directory)
{
    private const int MaximumBytes = 64 * 1024;
    private readonly object gate = new();
    public const string FileName = "diagnostico.log";
    public const string ArchiveName = "diagnostico.anterior.log";

    public void Record(string operation, int? windowsCode)
    {
        var line = $"[{DateTimeOffset.UtcNow:O}] {operation} | Windows {windowsCode?.ToString() ?? "—"}{Environment.NewLine}";
        lock (gate)
        {
            try
            {
                Directory.CreateDirectory(directory);
                var path = Path.Combine(directory, FileName);
                var length = new FileInfo(path);
                if (length.Exists && length.Length + Encoding.UTF8.GetByteCount(line) > MaximumBytes)
                    File.Move(path, Path.Combine(directory, ArchiveName), overwrite: true);
                File.AppendAllText(path, line, Encoding.UTF8);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // Un fallo del registro nunca impide el control del motor.
            }
        }
    }
}
