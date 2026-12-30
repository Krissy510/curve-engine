using System.Globalization;
using CurveEngine.Demo;

// A menu loop over DemoSession. It ends on 6, when the input runs out, or after a failed save.
// With --snapshot <file>, every adopted curve is saved there, and the next run restores it.
// --bench prints the single-thread against parallel timings and the live path timings, then exits. Use -c Release.
// --load times value and risk for synthetic portfolios, then exits. It takes several minutes.
if (args is ["--bench"])
{
    DvBenchmark.Run(Console.Out);
    return 0;
}

if (args is ["--load"])
{
    PortfolioLoad.Run(Console.Out);
    return 0;
}

string? snapshotPath = null;
if (args is ["--snapshot", var path])
{
    if (string.IsNullOrWhiteSpace(path))
    {
        Console.WriteLine("--snapshot needs a file name.");
        return 1;
    }

    snapshotPath = path;
}
else if (args.Length != 0)
{
    Console.WriteLine("Usage: dotnet run -- [--snapshot <file> | --bench | --load]");
    return 1;
}

OpenResult opened;
try
{
    opened = DemoSession.Open(snapshotPath);
}
catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
{
    Console.WriteLine($"Could not open the snapshot file: {exception.Message}");
    return 1;
}
if (opened.Session is null)
{
    Console.WriteLine($"Could not restore: {opened.Error}");
    Console.WriteLine("The file was left alone. Fix or delete it to start again.");
    return 1;
}

var session = opened.Session;
var culture = CultureInfo.InvariantCulture;
var explainedFilledIn = false;
var quit = false;

Console.WriteLine("Curve engine demo. All quotes are synthetic.");
if (snapshotPath is not null)
    Console.WriteLine(opened.Restored
        ? $"Restored curve version {session.Show().Snapshot.Version} from {snapshotPath}."
        : $"No saved curve yet. Started fresh, and saving to {snapshotPath}.");
PrintSwap();

Show();

var failed = false;
while (!quit && !failed)
{
    Console.WriteLine();
    Console.WriteLine("1) Play the scripted updates   2) Send a quote   3) Show the curve and swap value   4) Change the swap   5) Remove a quote   6) Quit");
    Console.Write("> ");

    var choice = Console.ReadLine();
    if (choice is null || choice.Trim() == "6")
        break;

    switch (choice.Trim())
    {
        case "1":
            foreach (var quote in DemoSession.ScriptedQuotes)
            {
                if (failed)
                    break;

                await SendAndReport(quote);
            }
            break;
        case "2":
            Console.Write("Years: ");
            var years = Console.ReadLine();
            Console.Write("Rate in percent, such as 3.9: ");
            var percent = Console.ReadLine();
            if (years is null || percent is null)
            {
                quit = true;
                break;
            }

            var parsed = QuoteInput.Parse(years, percent);
            if (parsed.Quote is null)
                Console.WriteLine($"Not sent. {parsed.Error}");
            else
                await SendAndReport(parsed.Quote);
            break;
        case "3":
            Show();
            break;
        case "4":
            Console.WriteLine("Press Enter to keep what is in brackets.");
            Console.Write($"Years ({session.Swap.Years}): ");
            var swapYears = Console.ReadLine();
            Console.Write($"Fixed rate in percent ({(session.Swap.FixedRate * 100).ToString("0.####", culture)}): ");
            var swapPercent = Console.ReadLine();
            Console.Write($"Amount in dollars ({session.Swap.Amount.ToString("#,##0.##", culture)}): ");
            var swapAmount = Console.ReadLine();
            if (swapYears is null || swapPercent is null || swapAmount is null)
            {
                quit = true;
                break;
            }

            var swapInput = QuoteInput.ParseSwap(session.Swap, swapYears, swapPercent, swapAmount);
            if (swapInput.Swap is null)
            {
                Console.WriteLine($"Not changed. {swapInput.Error}");
                break;
            }

            try
            {
                session.SetSwap(swapInput.Swap);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Console.WriteLine($"The swap is changed for now, but its amount could not be saved: {exception.Message}");
            }

            PrintSwap();
            Show();
            break;
        case "5":
            Console.Write("Remove the quote for which year: ");
            var removeText = Console.ReadLine();
            if (removeText is null)
            {
                quit = true;
                break;
            }

            if (!int.TryParse(removeText.Trim(), NumberStyles.Integer, culture, out var removeYear))
            {
                Console.WriteLine($"Not removed. '{removeText}' is not a whole number of years.");
                break;
            }

            try
            {
                var removed = await session.RemoveQuote(removeYear);
                if (!removed.Removed)
                {
                    Console.WriteLine($"Not removed. {removed.Message}");
                    break;
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Console.WriteLine($"The snapshot could not be saved: {exception.Message}");
                Console.WriteLine("The live curve has stopped. Quitting.");
                failed = true;
                break;
            }

            Console.WriteLine($"Removed the {removeYear}-year quote. The curve was rebuilt, so its version starts again at 1.");
            Show();
            break;
        default:
            Console.WriteLine("Type 1, 2, 3, 4, 5 or 6.");
            break;
    }
}

try
{
    await session.Stop();
}
catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
{
    if (!failed)
        Console.WriteLine($"The snapshot could not be saved: {exception.Message}");
    return 1;
}

Console.WriteLine("Stopped.");
return failed ? 1 : 0;

void PrintSwap()
{
    var swap = session.Swap;
    Console.WriteLine($"The swap: you pay {swap.FixedRate.ToString("P2", culture)} fixed for {swap.Years} years on ${swap.Amount.ToString("#,##0.##", culture)}.");
}

async Task SendAndReport(CurveEngine.SwapQuote quote)
{
    Console.WriteLine();
    Console.WriteLine($"Sending the {quote.Years}-year quote at {(quote.Rate * 100).ToString("0.####", culture)}%");

    var outcome = await session.Send(quote);
    switch (outcome.Kind)
    {
        case SendOutcomeKind.Adopted:
            Show();
            break;
        case SendOutcomeKind.Rejected:
            Console.WriteLine($"Rejected: {outcome.Rejection!.Error.Message}");
            Console.WriteLine("The curve did not change.");
            break;
        case SendOutcomeKind.Failed:
            Console.WriteLine($"The snapshot could not be saved: {outcome.Failure}");
            Console.WriteLine("The live curve has stopped. Quitting.");
            failed = true;
            break;
        default:
            Console.WriteLine("No answer in time. The curve may not have changed.");
            break;
    }
}

void Show()
{
    var view = session.Show();
    Console.WriteLine($"Curve version {view.Snapshot.Version}");
    if (!explainedFilledIn)
    {
        Console.WriteLine("(A filled-in rate is what a swap of that length would pay on this curve. It is not a quote.)");
        explainedFilledIn = true;
    }

    Console.WriteLine($"  {"Year",-6}{"Quote",-18}Discount factor");

    foreach (var year in Enumerable.Range(1, view.Snapshot.Curve.LastYear))
    {
        var quote = view.Snapshot.Quotes.FirstOrDefault(q => q.Years == year);
        var rate = quote is null
            ? $"filled in, {(DemoSession.ImpliedRate(view.Snapshot.Curve, year) * 100).ToString("0.00", culture)}%"
            : $"{(quote.Rate * 100).ToString("0.####", culture)}%";
        Console.WriteLine($"  {year,-6}{rate,-18}{view.Snapshot.Curve.FactorAt(year).ToString("0.000000", culture)}");
    }

    Console.WriteLine(view.SwapValue.Value is { } value
        ? DemoSession.DescribeValue(value, culture)
        : $"Swap value: {view.SwapValue.Error!.Message}");
}
