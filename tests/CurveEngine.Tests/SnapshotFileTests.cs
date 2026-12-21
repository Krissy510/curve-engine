using CurveEngine.Live;

namespace CurveEngine.Tests;

/// <summary>Saving and loading the snapshot file. All quotes are synthetic.</summary>
public class SnapshotFileTests
{
    private string _folder = null!;
    private string Path => System.IO.Path.Combine(_folder, "snapshot.json");

    [SetUp]
    public void MakeFolder()
    {
        _folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "curve-engine-tests-" + Guid.NewGuid());
        Directory.CreateDirectory(_folder);
    }

    [TearDown]
    public void DeleteFolder() => Directory.Delete(_folder, recursive: true);

    private static CurveSnapshot Snapshot(int version, params SwapQuote[] quotes) => Snapshot(version, GapFill.LogLinear, quotes);

    private static CurveSnapshot Snapshot(int version, GapFill gapFill, params SwapQuote[] quotes) =>
        new(Curve.Build(quotes, gapFill).Curve!, quotes, version);

    [Test]
    public void Save_then_Load_gives_back_the_same_version_gap_fill_and_quotes()
    {
        var quotes = new[] { new SwapQuote(1, 0.04), new SwapQuote(2, 0.039), new SwapQuote(5, 0.0391) };

        SnapshotFile.Save(Path, Snapshot(7, GapFill.Linear, quotes), "USD");
        var loaded = SnapshotFile.Load(Path);

        Assert.Multiple(() =>
        {
            Assert.That(loaded.Error, Is.Null);
            Assert.That(loaded.State!.Version, Is.EqualTo(7));
            Assert.That(loaded.State.GapFill, Is.EqualTo(GapFill.Linear));
            Assert.That(loaded.State.Currency, Is.EqualTo("USD"));
            Assert.That(loaded.State.Quotes, Is.EqualTo(quotes));
        });
    }

    [Test]
    public void Rates_that_are_not_tidy_decimals_come_back_exactly()
    {
        // 0.1 + 0.2 is 0.30000000000000004. Any rounding in the file would change the curve.
        var quotes = new[] { new SwapQuote(1, 0.1 + 0.2 - 0.26), new SwapQuote(2, 1.0 / 3.0 / 10), new SwapQuote(3, -0.0049999999999999) };

        SnapshotFile.Save(Path, Snapshot(1, quotes), "USD");
        var loaded = SnapshotFile.Load(Path);

        Assert.That(loaded.State!.Quotes.Select(quote => BitConverter.DoubleToInt64Bits(quote.Rate)),
            Is.EqualTo(quotes.Select(quote => BitConverter.DoubleToInt64Bits(quote.Rate))));
    }

    [Test]
    public void Save_replaces_the_old_file_and_leaves_no_temp_file()
    {
        SnapshotFile.Save(Path, Snapshot(1, new SwapQuote(1, 0.04)), "USD");
        SnapshotFile.Save(Path, Snapshot(2, new SwapQuote(1, 0.05)), "USD");

        Assert.Multiple(() =>
        {
            Assert.That(SnapshotFile.Load(Path).State!.Version, Is.EqualTo(2));
            Assert.That(Directory.GetFiles(_folder), Is.EqualTo(new[] { Path }));
        });
    }

    [Test]
    public void A_leftover_temp_file_from_a_crash_is_ignored()
    {
        SnapshotFile.Save(Path, Snapshot(3, new SwapQuote(1, 0.04)), "USD");
        File.WriteAllText(Path + ".tmp", "{ half a file");

        Assert.That(SnapshotFile.Load(Path).State!.Version, Is.EqualTo(3));
    }

    [Test]
    public void A_missing_file_returns_FileMissing()
    {
        var loaded = SnapshotFile.Load(Path);

        Assert.Multiple(() =>
        {
            Assert.That(loaded.State, Is.Null);
            Assert.That(loaded.Error!.Kind, Is.EqualTo(RestoreErrorKind.FileMissing));
        });
    }

    private const string Good = """{"format":1,"version":2,"currency":"USD","gapFill":"LogLinear","quotes":[{"years":1,"rate":0.04}]}""";

    [TestCase("")]
    [TestCase("not json")]
    [TestCase("""{"format":1,"version":2,"currency":"USD","gapFill":"LogLinear","quotes":[{"years":1,"rate":0.04}]""")]   // cut off
    [TestCase("[]")]
    [TestCase("null")]
    [TestCase("""{"version":2,"currency":"USD","gapFill":"LogLinear","quotes":[{"years":1,"rate":0.04}]}""")]           // no format
    [TestCase("""{"format":1,"currency":"USD","gapFill":"LogLinear","quotes":[{"years":1,"rate":0.04}]}""")]            // no version
    [TestCase("""{"format":1,"version":0,"currency":"USD","gapFill":"LogLinear","quotes":[{"years":1,"rate":0.04}]}""")]
    [TestCase("""{"format":1,"version":"2","currency":"USD","gapFill":"LogLinear","quotes":[{"years":1,"rate":0.04}]}""")]
    [TestCase("""{"format":1,"version":2,"currency":"USD","quotes":[{"years":1,"rate":0.04}]}""")]     // no gapFill
    [TestCase("""{"format":1,"version":2,"gapFill":"LogLinear","quotes":[{"years":1,"rate":0.04}]}""")]            // no currency
    [TestCase("""{"format":1,"version":2,"currency":7,"gapFill":"LogLinear","quotes":[{"years":1,"rate":0.04}]}""")]
    [TestCase("""{"format":1,"version":2,"currency":" ","gapFill":"LogLinear","quotes":[{"years":1,"rate":0.04}]}""")]
    [TestCase("""{"format":1,"version":2,"currency":"USD","gapFill":7,"quotes":[{"years":1,"rate":0.04}]}""")]
    [TestCase("""{"format":1,"version":2,"currency":"USD","gapFill":"7","quotes":[{"years":1,"rate":0.04}]}""")]
    [TestCase("""{"format":1,"version":2,"currency":"USD","gapFill":"Cubic","quotes":[{"years":1,"rate":0.04}]}""")]
    [TestCase("""{"format":1,"version":2,"currency":"USD","gapFill":"LogLinear"}""")]                                    // no quotes
    [TestCase("""{"format":1,"version":2,"currency":"USD","gapFill":"LogLinear","quotes":null}""")]
    [TestCase("""{"format":1,"version":2,"currency":"USD","gapFill":"LogLinear","quotes":[null]}""")]
    [TestCase("""{"format":1,"version":2,"currency":"USD","gapFill":"LogLinear","quotes":[{"years":1}]}""")]            // no rate
    [TestCase("""{"format":1,"version":2,"currency":"USD","gapFill":"LogLinear","quotes":[{"rate":0.04}]}""")]          // no years
    [TestCase("""{"format":1,"version":2,"currency":"USD","gapFill":"LogLinear","quotes":[{"years":1.5,"rate":0.04}]}""")]
    [TestCase("""{"format":1,"version":2,"currency":"USD","gapFill":"LogLinear","quotes":[{"years":1,"rate":"0.04"}]}""")]
    [TestCase("""{"format":1,"version":2,"currency":"\uD800","gapFill":"LogLinear","quotes":[{"years":1,"rate":0.04}]}""")]   // lone surrogate
    [TestCase("""{"format":1,"version":2,"currency":"USD","gapFill":"\uDC00","quotes":[{"years":1,"rate":0.04}]}""")]
    [TestCase("""{"format":1,"version":2,"currency":"USD","gapFill":"0","quotes":[{"years":1,"rate":0.04}]}""")]
    [TestCase("""{"format":1,"version":2,"currency":"USD","gapFill":" LogLinear","quotes":[{"years":1,"rate":0.04}]}""")]
    [TestCase("""{"format":1,"version":2,"currency":"USD","gapFill":"loglinear","quotes":[{"years":1,"rate":0.04}]}""")]
    [TestCase("""{"format":1,"version":3000000000,"currency":"USD","gapFill":"LogLinear","quotes":[{"years":1,"rate":0.04}]}""")]
    [TestCase("""{"format":"1","version":2,"currency":"USD","gapFill":"LogLinear","quotes":[{"years":1,"rate":0.04}]}""")]
    public void A_damaged_file_returns_FileCorrupt_and_never_throws(string content)
    {
        File.WriteAllText(Path, content);

        var loaded = SnapshotFile.Load(Path);

        Assert.Multiple(() =>
        {
            Assert.That(loaded.State, Is.Null);
            Assert.That(loaded.Error!.Kind, Is.EqualTo(RestoreErrorKind.FileCorrupt));
        });
    }

    [Test]
    public void A_bad_UTF8_byte_in_a_text_value_returns_FileCorrupt()
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(Good.Replace("USD", "U?D"));
        bytes[Array.IndexOf(bytes, (byte)'?')] = 0xFF;
        File.WriteAllBytes(Path, bytes);

        Assert.That(SnapshotFile.Load(Path).Error!.Kind, Is.EqualTo(RestoreErrorKind.FileCorrupt));
    }

    [Test]
    public void A_path_in_a_missing_folder_returns_FileMissing()
    {
        var loaded = SnapshotFile.Load(System.IO.Path.Combine(_folder, "nope", "snapshot.json"));

        Assert.That(loaded.Error!.Kind, Is.EqualTo(RestoreErrorKind.FileMissing));
    }

    [Test]
    public void A_malformed_property_name_never_throws()
    {
        var cases = new (string Name, byte[] Content, bool Loads)[]
        {
            ("extra name with a lone surrogate", Bytes(Good.Insert(1, "\"\\uD800extra\":1,")), true),
            ("format name with a lone surrogate", Bytes(Good.Replace("\"format\"", "\"\\uD800ormat\"")), false),
            ("years name with a lone surrogate", Bytes(Good.Replace("\"years\"", "\"\\uD800ears\"")), false),
            ("rate name with a lone surrogate", Bytes(Good.Replace("\"rate\"", "\"\\uD800ate\"")), false),
            ("format name with a bad byte", WithBadByte(Good.Replace("\"format\"", "\"XXXXXX\""), "XXXXXX"), false),
            ("years name with a bad byte", WithBadByte(Good.Replace("\"years\"", "\"XXXXX\""), "XXXXX"), false),
        };

        foreach (var (name, content, loads) in cases)
        {
            File.WriteAllBytes(Path, content);

            var loaded = SnapshotFile.Load(Path);

            Assert.That(loaded.State is not null, Is.EqualTo(loads), name);
            if (!loads)
                Assert.That(loaded.Error!.Kind, Is.EqualTo(RestoreErrorKind.FileCorrupt), name);
        }
    }

    private static byte[] Bytes(string text) => System.Text.Encoding.UTF8.GetBytes(text);

    private static byte[] WithBadByte(string text, string marker)
    {
        var bytes = Bytes(text);
        bytes[text.IndexOf(marker, StringComparison.Ordinal)] = 0xFF;
        return bytes;
    }

    [Test]
    public void The_good_sample_used_above_loads()
    {
        File.WriteAllText(Path, Good);

        Assert.That(SnapshotFile.Load(Path).Error, Is.Null);
    }

    [Test]
    public void An_unknown_format_number_returns_UnsupportedFormat()
    {
        File.WriteAllText(Path, Good.Replace("\"format\":1", "\"format\":2"));

        Assert.That(SnapshotFile.Load(Path).Error!.Kind, Is.EqualTo(RestoreErrorKind.UnsupportedFormat));
    }

    [Test]
    public void A_null_or_empty_path_throws()
    {
        Assert.Throws<ArgumentNullException>(() => SnapshotFile.Load(null!));
        Assert.Throws<ArgumentException>(() => SnapshotFile.Load(""));
        Assert.Throws<ArgumentException>(() => SnapshotFile.Load("  "));
    }
}
