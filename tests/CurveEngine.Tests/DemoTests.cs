using CurveEngine.Demo;
using CurveEngine.Live;

namespace CurveEngine.Tests;

/// <summary>The demo's parsing and actions. The menu loop itself is not tested. All quotes are synthetic.</summary>
public class DemoTests
{
    [TestCase("5", "3.9", 5, 0.039)]
    [TestCase(" 10 ", " 4.25% ", 10, 0.0425)]
    [TestCase("1", "-0.5", 1, -0.005)]
    [TestCase("2", "0", 2, 0.0)]
    public void Parse_turns_percent_into_a_fraction(string years, string percent, int expectedYears, double expectedRate)
    {
        var result = QuoteInput.Parse(years, percent);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.Null);
            Assert.That(result.Quote, Is.EqualTo(new SwapQuote(expectedYears, expectedRate)));
        });
    }

    [TestCase("abc", "3.9")]
    [TestCase("2.5", "3.9")]
    [TestCase("", "3.9")]
    [TestCase(null, "3.9")]
    [TestCase("5", "abc")]
    [TestCase("5", "")]
    [TestCase("5", null)]
    [TestCase("5", "NaN")]
    [TestCase("5", "3,9")]
    public void Parse_returns_a_message_for_a_typo_and_never_throws(string? years, string? percent)
    {
        var result = QuoteInput.Parse(years, percent);

        Assert.Multiple(() =>
        {
            Assert.That(result.Quote, Is.Null);
            Assert.That(result.Error, Is.Not.Empty);
        });
    }

    [Test]
    public void Parse_passes_on_a_valid_number_that_makes_a_bad_quote()
    {
        Assert.Multiple(() =>
        {
            Assert.That(QuoteInput.Parse("0", "3.9").Quote, Is.EqualTo(new SwapQuote(0, 0.039)));
            Assert.That(QuoteInput.Parse("5", "150").Quote, Is.EqualTo(new SwapQuote(5, 1.5)));
        });
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task The_scripted_quotes_give_the_hand_numbers_and_the_bad_one_is_rejected()
    {
        var token = TestContext.CurrentContext.CancellationToken;
        var session = DemoSession.Start();
        var values = new List<double>();
        var outcomes = new List<SendOutcomeKind>();

        foreach (var quote in DemoSession.ScriptedQuotes)
        {
            var outcome = await session.Send(quote).WaitAsync(token);
            outcomes.Add(outcome.Kind);
            values.Add(session.Show().SwapValue.Value!.Value);
        }
        await session.Stop().WaitAsync(token);

        Assert.Multiple(() =>
        {
            Assert.That(outcomes, Is.EqualTo(new[]
            {
                SendOutcomeKind.Adopted, SendOutcomeKind.Adopted, SendOutcomeKind.Adopted,
                SendOutcomeKind.Rejected, SendOutcomeKind.Adopted
            }));
            Assert.That(values[0], Is.EqualTo(-134_541).Within(1));
            Assert.That(values[1], Is.EqualTo(0).Within(1));
            Assert.That(values[2], Is.EqualTo(4_465).Within(1));
            Assert.That(values[3], Is.EqualTo(values[2]), "a rejected quote leaves the swap value alone");
            Assert.That(values[4], Is.EqualTo(221_678).Within(1));
        });
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task Send_reports_a_timeout_when_the_worker_does_not_answer()
    {
        var token = TestContext.CurrentContext.CancellationToken;
        using var gate = new ManualResetEventSlim();
        var live = LiveCurve.Start(DemoSession.StartingQuotes, GapFill.LogLinear, (snapshot, batch, gapFill) =>
        {
            gate.Wait(token);
            return BatchUpdate.Apply(snapshot, batch, gapFill);
        }).Live!;
        var session = new DemoSession(live, TimeSpan.FromMilliseconds(50));

        try
        {
            var outcome = await session.Send(new SwapQuote(5, 0.04)).WaitAsync(token);

            Assert.That(outcome.Kind, Is.EqualTo(SendOutcomeKind.TimedOut));
        }
        finally
        {
            gate.Set();
        }
        await session.Stop().WaitAsync(token);
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task A_late_answer_for_a_timed_out_quote_does_not_answer_the_next_one()
    {
        using var entered = new ManualResetEventSlim();
        using var gate = new ManualResetEventSlim();
        var calls = 0;
        var live = LiveCurve.Start(DemoSession.StartingQuotes, GapFill.LogLinear, (snapshot, batch, gapFill) =>
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                entered.Set();
                gate.Wait(TestContext.CurrentContext.CancellationToken);
            }
            return BatchUpdate.Apply(snapshot, batch, gapFill);
        }).Live!;
        var session = new DemoSession(live, TimeSpan.FromMilliseconds(300));

        var token = TestContext.CurrentContext.CancellationToken;
        try
        {
            // Wait until the worker holds the first quote, so the late answer really is late.
            var first = session.Send(new SwapQuote(5, 0.04));
            entered.Wait(token);
            var late = await first.WaitAsync(token);

            // The bad quote is sent while the first one is still held.
            var bad = session.Send(new SwapQuote(5, 1.5));
            gate.Set();

            Assert.Multiple(async () =>
            {
                Assert.That(late.Kind, Is.EqualTo(SendOutcomeKind.TimedOut));
                Assert.That((await bad.WaitAsync(token)).Kind, Is.EqualTo(SendOutcomeKind.Rejected));
            });
        }
        finally
        {
            gate.Set();
        }
        await session.Stop().WaitAsync(token);
    }

    [Test]
    public void ImpliedRate_of_a_quoted_year_is_the_quote_and_of_a_filled_year_lies_between_its_neighbours()
    {
        var curve = Curve.Build(DemoSession.StartingQuotes).Curve!;

        Assert.Multiple(() =>
        {
            Assert.That(DemoSession.ImpliedRate(curve, 3), Is.EqualTo(0.0385).Within(1e-9));
            Assert.That(DemoSession.ImpliedRate(curve, 5), Is.EqualTo(0.039).Within(1e-9));
            Assert.That(DemoSession.ImpliedRate(curve, 4), Is.InRange(0.0385, 0.039));
        });
    }

    [TestCase(-134_541.0, "-134,541.00", "receiver gains")]
    [TestCase(4_465.0, "+4,465.00", "payer gains")]
    [TestCase(0.0, "0.00 dollars", "Neither")]
    [TestCase(-0.0000001, "0.00 dollars", "Neither")]
    [TestCase(0.004, "0.00 dollars", "Neither")]
    [TestCase(-0.37, "-0.37", "receiver gains")]
    public void DescribeValue_says_who_gains(double value, string number, string who)
    {
        var text = DemoSession.DescribeValue(value, System.Globalization.CultureInfo.InvariantCulture);

        Assert.That(text, Does.Contain(number).And.Contain(who));
    }

    [TestCase(double.NaN)]
    [TestCase(double.PositiveInfinity)]
    public void DescribeValue_throws_for_a_value_that_is_not_a_number(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => DemoSession.DescribeValue(value, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Test]
    public void DescribeValue_uses_the_format_for_zero_too()
    {
        var french = System.Globalization.CultureInfo.GetCultureInfo("fr-FR");

        Assert.Multiple(() =>
        {
            Assert.That(DemoSession.DescribeValue(0.0, french), Does.Contain("0,00"));
            Assert.That(DemoSession.DescribeValue(0.01, french), Does.Contain("0,01"));
        });
    }

    [TestCase("5000000", 5_000_000.0)]
    [TestCase(" $5,000,000 ", 5_000_000.0)]
    [TestCase("2500.50", 2_500.5)]
    public void ParseAmount_reads_dollars(string text, double expected)
    {
        var result = QuoteInput.ParseAmount(text);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.Null);
            Assert.That(result.Amount, Is.EqualTo(expected));
        });
    }

    [TestCase("abc")]
    [TestCase("")]
    [TestCase(null)]
    [TestCase("0")]
    [TestCase("-100")]
    [TestCase("NaN")]
    [TestCase("5$000")]
    [TestCase("$$5000000")]
    [TestCase("5000000$")]
    public void ParseAmount_returns_a_message_for_a_typo_or_a_bad_amount(string? text)
    {
        var result = QuoteInput.ParseAmount(text);

        Assert.Multiple(() =>
        {
            Assert.That(result.Amount, Is.Null);
            Assert.That(result.Error, Is.Not.Empty);
        });
    }

    [Test]
    public async Task SetAmount_scales_the_swap_value_and_keeps_the_rest_of_the_swap()
    {
        var session = DemoSession.Start();
        try
        {
            await session.Send(new SwapQuote(5, 0.036));
            var before = session.Show().SwapValue.Value!.Value;

            session.SetAmount(DemoSession.DemoSwap.Amount * 2);
            var after = session.Show().SwapValue.Value!.Value;

            Assert.Multiple(() =>
            {
                Assert.That(after, Is.EqualTo(before * 2).Within(1e-6));
                Assert.That(session.Swap.FixedRate, Is.EqualTo(DemoSession.DemoSwap.FixedRate));
                Assert.That(session.Swap.Years, Is.EqualTo(DemoSession.DemoSwap.Years));
            });
        }
        finally
        {
            await session.Stop();
        }
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task Open_with_a_snapshot_file_starts_fresh_then_restores_the_same_curve()
    {
        var folder = Path.Combine(Path.GetTempPath(), "curve-engine-tests-" + Guid.NewGuid());
        Directory.CreateDirectory(folder);
        try
        {
            var path = Path.Combine(folder, "demo.json");

            var first = DemoSession.Open(path);
            await first.Session!.Send(new SwapQuote(5, 0.044));
            await first.Session.Stop();
            var before = first.Session.Show();

            var second = DemoSession.Open(path);
            var after = second.Session!.Show();
            await second.Session.Stop();

            Assert.Multiple(() =>
            {
                Assert.That(first.Restored, Is.False);
                Assert.That(second.Restored, Is.True);
                Assert.That(after.Snapshot.Version, Is.EqualTo(before.Snapshot.Version));
                Assert.That(after.Snapshot.Quotes, Is.EqualTo(before.Snapshot.Quotes));
                Assert.That(after.SwapValue.Value, Is.EqualTo(before.SwapValue.Value));
            });
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    public void ParseSwap_keeps_what_is_left_blank_and_changes_the_rest()
    {
        var result = QuoteInput.ParseSwap(DemoSession.DemoSwap, "3", " ", "$5,000,000");

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.Null);
            Assert.That(result.Swap, Is.EqualTo(new Swap(3, 0.039, 5_000_000)));
        });
    }

    [TestCase("3", "", 3, 0.039)]
    [TestCase("", "4.1", 5, 0.041)]
    [TestCase("", "4.1%", 5, 0.041)]
    [TestCase("", "0.07", 5, 0.0007)]
    public void ParseSwap_changes_only_what_was_typed(string years, string percent, int expectedYears, double expectedRate)
    {
        var result = QuoteInput.ParseSwap(DemoSession.DemoSwap, years, percent, "");

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.Null);
            Assert.That(result.Swap, Is.EqualTo(DemoSession.DemoSwap with { Years = expectedYears, FixedRate = expectedRate }));
        });
    }

    [Test]
    public void ParseSwap_keeps_the_old_rate_exactly_when_only_the_years_are_typed()
    {
        // 0.0007 * 100 is 0.06999999999999999, so a round trip through percent text would change this rate.
        foreach (var rate in new[] { 0.07, 0.0007 })
        {
            var current = new Swap(5, rate, 1_000_000);

            var result = QuoteInput.ParseSwap(current, "3", "", "");

            Assert.That(result.Swap, Is.EqualTo(current with { Years = 3 }));
        }
    }

    [TestCase("x", "", "")]
    [TestCase("", "abc", "")]
    [TestCase("", "", "-5")]
    public void ParseSwap_returns_a_message_for_a_typo_and_keeps_nothing(string years, string percent, string amount)
    {
        var result = QuoteInput.ParseSwap(DemoSession.DemoSwap, years, percent, amount);

        Assert.Multiple(() =>
        {
            Assert.That(result.Swap, Is.Null);
            Assert.That(result.Error, Is.Not.Empty);
        });
    }

    [Test]
    public async Task SetSwap_changes_years_rate_and_amount()
    {
        var session = DemoSession.Start();
        try
        {
            session.SetSwap(new Swap(3, 0.04, 1_000_000));

            Assert.That(session.Swap, Is.EqualTo(new Swap(3, 0.04, 1_000_000)));
        }
        finally
        {
            await session.Stop();
        }
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task SetSwap_saves_only_the_amount_so_years_and_rate_go_back_after_a_restart()
    {
        var folder = NewFolder();
        try
        {
            var path = Path.Combine(folder, "demo.json");

            var first = DemoSession.Open(path).Session!;
            first.SetSwap(new Swap(3, 0.04, 2_500_000));
            await first.Stop();

            var second = DemoSession.Open(path).Session!;
            await second.Stop();

            Assert.That(second.Swap, Is.EqualTo(DemoSession.DemoSwap with { Amount = 2_500_000 }));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    public async Task RemoveQuote_fills_the_year_in_again()
    {
        var session = DemoSession.Start();
        try
        {
            var outcome = await session.RemoveQuote(2);
            var snapshot = session.Show().Snapshot;

            Assert.Multiple(() =>
            {
                Assert.That(outcome.Removed, Is.True);
                Assert.That(snapshot.Quotes.Select(q => q.Years), Is.EqualTo(new[] { 1, 3, 5 }));
                Assert.That(snapshot.Curve.LastYear, Is.EqualTo(5));
            });
        }
        finally
        {
            await session.Stop();
        }
    }

    [Test]
    public async Task Removing_the_longest_quote_makes_the_curve_end_earlier_and_a_5_year_swap_BeyondCurve()
    {
        var session = DemoSession.Start();
        try
        {
            await session.RemoveQuote(5);
            var view = session.Show();

            Assert.Multiple(() =>
            {
                Assert.That(view.Snapshot.Curve.LastYear, Is.EqualTo(3));
                Assert.That(view.SwapValue.Error!.Kind, Is.EqualTo(SwapErrorKind.BeyondCurve));
            });
        }
        finally
        {
            await session.Stop();
        }
    }

    [Test]
    public async Task A_refused_removal_leaves_the_live_curve_running_and_unchanged()
    {
        var session = DemoSession.Start();
        try
        {
            var before = session.Show().Snapshot;
            var missing = await session.RemoveQuote(4);
            var afterMissing = session.Show().Snapshot;
            var sent = await session.Send(new SwapQuote(5, 0.044));

            foreach (var years in new[] { 5, 3, 2 })
                await session.RemoveQuote(years);
            var beforeLast = session.Show().Snapshot;
            var last = await session.RemoveQuote(1);
            var afterLast = session.Show().Snapshot;

            Assert.Multiple(() =>
            {
                Assert.That(missing.Removed, Is.False);
                Assert.That(missing.Message, Does.Contain("4-year"));
                Assert.That(afterMissing, Is.SameAs(before));
                Assert.That(sent.Kind, Is.EqualTo(SendOutcomeKind.Adopted));
                Assert.That(last.Removed, Is.False);
                Assert.That(afterLast, Is.SameAs(beforeLast));
                Assert.That(afterLast.Quotes.Select(q => q.Years), Is.EqualTo(new[] { 1 }));
            });
        }
        finally
        {
            await session.Stop();
        }
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task Removing_a_quote_keeps_a_Linear_gap_fill_from_a_restored_snapshot()
    {
        var folder = NewFolder();
        try
        {
            var path = Path.Combine(folder, "demo.json");
            var started = LiveCurve.Start(DemoSession.StartingQuotes, GapFill.Linear, path);
            await started.Live!.StopAsync();

            var session = DemoSession.Open(path).Session!;
            await session.RemoveQuote(2);
            var gapFill = session.Show().Snapshot.Curve.GapFill;
            await session.Stop();

            var reopened = DemoSession.Open(path).Session!;
            var restored = reopened.Show().Snapshot.Curve.GapFill;
            await reopened.Stop();

            Assert.Multiple(() =>
            {
                Assert.That(gapFill, Is.EqualTo(GapFill.Linear));
                Assert.That(restored, Is.EqualTo(GapFill.Linear));
            });
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task A_removed_quote_stays_removed_after_a_restart_and_the_version_starts_again_at_1()
    {
        var folder = NewFolder();
        try
        {
            var path = Path.Combine(folder, "demo.json");

            var first = DemoSession.Open(path).Session!;
            await first.Send(new SwapQuote(5, 0.044));
            var versionBefore = first.Show().Snapshot.Version;
            await first.RemoveQuote(2);
            var versionAfter = first.Show().Snapshot.Version;
            await first.Stop();

            var second = DemoSession.Open(path).Session!;
            var restored = second.Show().Snapshot;
            await second.Stop();

            Assert.Multiple(() =>
            {
                Assert.That(versionBefore, Is.EqualTo(2));
                Assert.That(versionAfter, Is.EqualTo(1));
                Assert.That(restored.Version, Is.EqualTo(1));
                Assert.That(restored.Quotes.Select(q => q.Years), Is.EqualTo(new[] { 1, 3, 5 }));
                Assert.That(restored.Quotes.Single(q => q.Years == 5).Rate, Is.EqualTo(0.044));
            });
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static string NewFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "curve-engine-tests-" + Guid.NewGuid());
        Directory.CreateDirectory(folder);
        return folder;
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task The_swap_amount_chosen_by_the_user_comes_back_after_a_restart()
    {
        var folder = NewFolder();
        try
        {
            var path = Path.Combine(folder, "demo.json");

            var first = DemoSession.Open(path).Session!;
            first.SetAmount(946378376775.41773);   // a value that goes one step off if it is read back through decimal
            var before = first.Show();
            await first.Stop();

            var second = DemoSession.Open(path).Session!;
            var after = second.Show();
            await second.Stop();

            Assert.Multiple(() =>
            {
                Assert.That(second.Swap.Amount, Is.EqualTo(946378376775.41773));
                Assert.That(after.SwapValue.Value, Is.EqualTo(before.SwapValue.Value));
            });
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task A_missing_amount_file_means_the_default_amount()
    {
        var folder = NewFolder();
        try
        {
            var path = Path.Combine(folder, "demo.json");
            await DemoSession.Open(path).Session!.Stop();
            File.Delete(path + ".swap");

            var opened = DemoSession.Open(path);
            await opened.Session!.Stop();

            Assert.Multiple(() =>
            {
                Assert.That(opened.Restored, Is.True);
                Assert.That(opened.Session.Swap.Amount, Is.EqualTo(DemoSession.DemoSwap.Amount));
            });
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [TestCase("not a number")]
    [TestCase("-5000000")]
    [TestCase("")]
    [CancelAfter(30_000)]
    public async Task A_damaged_amount_file_is_refused_and_left_alone(string content)
    {
        var folder = NewFolder();
        try
        {
            var path = Path.Combine(folder, "demo.json");
            await DemoSession.Open(path).Session!.Stop();
            File.WriteAllText(path + ".swap", content);

            var opened = DemoSession.Open(path);

            Assert.Multiple(() =>
            {
                Assert.That(opened.Session, Is.Null);
                Assert.That(opened.Error, Does.Contain("swap amount file"));
                Assert.That(File.ReadAllText(path + ".swap"), Is.EqualTo(content));
            });
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task An_amount_path_that_cannot_be_read_is_reported_and_not_treated_as_missing()
    {
        var folder = NewFolder();
        try
        {
            var path = Path.Combine(folder, "demo.json");
            await DemoSession.Open(path).Session!.Stop();
            File.Delete(path + ".swap");
            Directory.CreateDirectory(path + ".swap");

            Assert.That(() => DemoSession.Open(path),
                Throws.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task A_fresh_start_replaces_an_old_amount_file_with_the_default()
    {
        var folder = NewFolder();
        try
        {
            var path = Path.Combine(folder, "demo.json");
            File.WriteAllText(path + ".swap", "5000000");

            var opened = DemoSession.Open(path);
            await opened.Session!.Stop();

            Assert.Multiple(() =>
            {
                Assert.That(opened.Restored, Is.False);
                Assert.That(opened.Session.Swap.Amount, Is.EqualTo(DemoSession.DemoSwap.Amount));
                Assert.That(File.ReadAllText(path + ".swap"), Is.EqualTo("10000000"));
            });
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    public void Open_with_a_damaged_file_returns_an_error_and_does_not_overwrite_it()
    {
        var path = Path.Combine(Path.GetTempPath(), "curve-engine-tests-" + Guid.NewGuid() + ".json");
        File.WriteAllText(path, "{ not json");
        try
        {
            var opened = DemoSession.Open(path);

            Assert.Multiple(() =>
            {
                Assert.That(opened.Session, Is.Null);
                Assert.That(opened.Error, Is.Not.Empty);
                Assert.That(File.ReadAllText(path), Is.EqualTo("{ not json"));
            });
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task A_failed_save_comes_back_as_Failed_and_not_as_an_exception()
    {
        var saves = 0;
        var live = LiveCurve.Start(DemoSession.StartingQuotes, GapFill.LogLinear, BatchUpdate.Apply, _ =>
        {
            if (++saves > 1)
                throw new IOException("disk full");
        }).Live!;
        var session = new DemoSession(live);

        var outcome = await session.Send(new SwapQuote(5, 0.044));
        var next = await session.Send(new SwapQuote(5, 0.045));   // the queue is closed now

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Kind, Is.EqualTo(SendOutcomeKind.Failed));
            Assert.That(outcome.Failure, Does.Contain("disk full"));
            Assert.That(next.Kind, Is.EqualTo(SendOutcomeKind.Failed));
            Assert.That(next.Failure, Does.Contain("disk full"));
        });
        Assert.ThrowsAsync<IOException>(async () => await session.Stop());
    }
}
