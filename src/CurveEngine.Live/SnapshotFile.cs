using System.Text.Json;

namespace CurveEngine.Live;

/// <summary>What Load returns from the file. The format number is checked, then dropped. The curve is not saved: it is rebuilt from the quotes.</summary>
internal sealed record SavedState(int Version, GapFill GapFill, string Currency, IReadOnlyList<SwapQuote> Quotes);

/// <summary>Load sets exactly one of these.</summary>
internal sealed record LoadResult(SavedState? State, RestoreError? Error);

/// <summary>
/// Saves and loads the latest snapshot as one small JSON file.
/// Save writes a temp file next to the target, flushes it, then moves it over the target,
/// so after a crash the file is the old one or the new one, never half of one.
/// </summary>
internal static class SnapshotFile
{
    public const int FormatVersion = 1;

    public static void Save(string path, CurveSnapshot snapshot, string currency)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(currency);
        ArgumentNullException.ThrowIfNull(snapshot);

        // Same folder as the target, so the move is a rename and not a copy.
        var temp = path + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            using (var writer = new Utf8JsonWriter(stream))
            {
                writer.WriteStartObject();
                writer.WriteNumber("format", FormatVersion);
                writer.WriteNumber("version", snapshot.Version);
                writer.WriteString("currency", currency);
                writer.WriteString("gapFill", snapshot.Curve.GapFill.ToString());
                writer.WriteStartArray("quotes");
                foreach (var quote in snapshot.Quotes)
                {
                    writer.WriteStartObject();
                    writer.WriteNumber("years", quote.Years);
                    writer.WriteNumber("rate", quote.Rate);   // shortest text that reads back as the same double
                    writer.WriteEndObject();
                }
                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            stream.Flush(flushToDisk: true);
        }

        File.Move(temp, path, overwrite: true);
    }

    /// <summary>
    /// Bad content returns an error. A null, empty or blank path throws, and so do file faults such as
    /// permission denied. Every field is checked for its kind here, so the curve build never sees a null or an undefined value.
    /// Values are left to the build: a rate of 1e999 or a repeated year loads, then the build returns an error.
    /// </summary>
    public static LoadResult Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        // No File.Exists: it says false for a file in an unreadable folder, which would hide lost data.
        // A permission fault throws here, as it should.
        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(path);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return Fail(RestoreErrorKind.FileMissing, $"No snapshot file at {path}.");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(bytes);
        }
        catch (JsonException)
        {
            return Fail(RestoreErrorKind.FileCorrupt, "The snapshot file is not valid JSON.");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return Fail(RestoreErrorKind.FileCorrupt, "The snapshot file does not hold an object.");

            if (!TryProperty(root, "format", out var format) || !TryInt(format, out var formatNumber))
                return Fail(RestoreErrorKind.FileCorrupt, "The snapshot file has no format number.");
            if (formatNumber != FormatVersion)
                return Fail(RestoreErrorKind.UnsupportedFormat, $"The snapshot file has format {formatNumber}. This code reads format {FormatVersion}.");

            if (!TryProperty(root, "version", out var versionElement)
                || !TryInt(versionElement, out var version)
                || version < 1)
                return Fail(RestoreErrorKind.FileCorrupt, "The snapshot file has no valid version (1 or more).");

            if (!TryProperty(root, "currency", out var currencyElement)
                || !TryString(currencyElement, out var currency)
                || string.IsNullOrWhiteSpace(currency))
                return Fail(RestoreErrorKind.FileCorrupt, "The snapshot file has no currency.");

            // Enum.TryParse alone accepts "0" and " LogLinear", so the name must also match exactly.
            if (!TryProperty(root, "gapFill", out var gapFillElement)
                || !TryString(gapFillElement, out var gapFillName)
                || !Enum.GetNames<GapFill>().Contains(gapFillName))
                return Fail(RestoreErrorKind.FileCorrupt, "The snapshot file has no valid gap fill method.");

            if (!TryProperty(root, "quotes", out var quotesElement) || quotesElement.ValueKind != JsonValueKind.Array)
                return Fail(RestoreErrorKind.FileCorrupt, "The snapshot file has no list of quotes.");

            var quotes = new List<SwapQuote>();
            foreach (var item in quotesElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object
                    || !TryProperty(item, "years", out var years) || !TryInt(years, out var yearsNumber)
                    || !TryProperty(item, "rate", out var rate) || !TryDouble(rate, out var rateNumber))
                    return Fail(RestoreErrorKind.FileCorrupt, "A quote in the snapshot file is missing or has an invalid years or rate.");

                quotes.Add(new SwapQuote(yearsNumber, rateNumber));
            }

            return new LoadResult(new SavedState(version, Enum.Parse<GapFill>(gapFillName), currency, quotes), null);
        }
    }

    // TryGetInt32 and TryGetDouble throw on a string or null, so check the kind first.
    private static bool TryInt(JsonElement element, out int value)
    {
        value = 0;
        return element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out value);
    }

    // TryGetProperty unescapes the names it compares, so a name with a lone surrogate throws even when the parse succeeded.
    private static bool TryProperty(JsonElement element, string name, out JsonElement value)
    {
        try
        {
            return element.TryGetProperty(name, out value);
        }
        catch (InvalidOperationException)
        {
            value = default;
            return false;
        }
    }

    // GetString throws on a bad UTF-8 byte or a lone surrogate escape, even though the parse succeeded.
    private static bool TryString(JsonElement element, out string value)
    {
        value = "";
        if (element.ValueKind != JsonValueKind.String)
            return false;

        try
        {
            value = element.GetString()!;
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private static bool TryDouble(JsonElement element, out double value)
    {
        value = 0;
        return element.ValueKind == JsonValueKind.Number && element.TryGetDouble(out value);
    }

    private static LoadResult Fail(RestoreErrorKind kind, string message) =>
        new(null, new RestoreError(kind, message));
}
