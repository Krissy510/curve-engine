using System.Globalization;

namespace CurveEngine.Demo;

/// <summary>
/// The demo's own file for the swap amount, next to the snapshot file. It is not part of the curve, so the library never sees it.
/// Save writes a temp file, flushes it, then moves it over the old one, the same way the snapshot file does.
/// </summary>
internal static class SwapAmountFile
{
    public static string PathFor(string snapshotPath) => snapshotPath + ".swap";

    public static void Save(string path, double amount)
    {
        var temp = path + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes(amount.ToString("R", CultureInfo.InvariantCulture));
            stream.Write(bytes);
            stream.Flush(flushToDisk: true);
        }

        File.Move(temp, path, overwrite: true);
    }

    /// <summary>
    /// Null when there is no file. A file that is not a valid amount returns an error. Other file faults throw.
    /// No File.Exists: it says false for a directory and for some access errors, which would hide them.
    /// </summary>
    public static AmountInputResult? Load(string path)
    {
        string text;
        try
        {
            text = File.ReadAllText(path).Trim();
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }

        // Not QuoteInput.ParseAmount: it goes through decimal, and a few amounts then come back one step off.
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var amount) && double.IsFinite(amount) && amount > 0
            ? new AmountInputResult(amount, null)
            : new AmountInputResult(null, $"The swap amount file {path} is damaged. Expected a number above zero, found '{text}'.");
    }
}
