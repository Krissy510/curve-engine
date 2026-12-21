namespace CurveEngine;

/// <summary>What $1 in a given year is worth today. Never changes once built.</summary>
public sealed class Curve
{
    // The longest US dollar swap that LCH, a large clearing house, accepts.
    private const int MaxYear = 51;

    private const double PriceTolerance = 1e-9;

    // Each step halves the range. 100 steps narrow it to about 1e-30, so a smaller factor is rejected.
    private const int HalvingSteps = 100;

    private readonly double[] _factors;

    private Curve(double[] factors, int[] filledYears, GapFill gapFill)
    {
        _factors = factors;
        FilledYears = Array.AsReadOnly(filledYears);
        GapFill = gapFill;
    }

    /// <summary>The method passed to Build, even if there was no gap to fill.</summary>
    public GapFill GapFill { get; }

    /// <summary>The years that had no quote, in order.</summary>
    public IReadOnlyList<int> FilledYears { get; }

    public static CurveResult Build(IReadOnlyList<SwapQuote> quotes, GapFill gapFill = GapFill.LogLinear)
    {
        ArgumentNullException.ThrowIfNull(quotes);
        if (quotes.Contains(null!))
            throw new ArgumentException("A quote is null.", nameof(quotes));
        if (!Enum.IsDefined(gapFill))
            throw new ArgumentOutOfRangeException(nameof(gapFill), gapFill, "Unknown way to fill a gap.");

        var error = FindBadQuote(quotes);
        if (error is not null)
            return new CurveResult(null, error);

        return BuildInYearOrder([.. quotes.OrderBy(quote => quote.Years)], gapFill);
    }

    /// <summary>The last year the curve covers, which is the year of the longest quote.</summary>
    public int LastYear => _factors.Length;

    public double FactorAt(int years)
    {
        if (years < 1 || years > _factors.Length)
            throw new ArgumentOutOfRangeException(
                nameof(years), years, $"The curve covers years 1 to {_factors.Length}.");

        return _factors[years - 1];
    }

    // Bad means: no quotes, a rate not between -1 and 1, a year not from 1 to 51,
    // the same year twice, or no year 1. If several are true, the first in that order is returned.
    private static CurveError? FindBadQuote(IReadOnlyList<SwapQuote> quotes)
    {
        if (quotes.Count == 0)
            return new CurveError(CurveErrorKind.NoQuotes, "There are no quotes.");

        foreach (var quote in quotes)
        {
            // NaN fails this, because every comparison with NaN is false.
            var isValid = quote.Rate > -1 && quote.Rate < 1;
            if (!isValid)
                return new CurveError(
                    CurveErrorKind.InvalidRate,
                    $"The {quote.Years}-year rate is {quote.Rate}. It must be between -1 and 1, so 3% is 0.03.");
        }

        foreach (var quote in quotes)
        {
            if (quote.Years < 1 || quote.Years > MaxYear)
                return new CurveError(
                    CurveErrorKind.InvalidYear,
                    $"A quote is for year {quote.Years}. It must be from 1 to {MaxYear}.");
        }

        var yearsSeen = new HashSet<int>();
        foreach (var quote in quotes)
        {
            if (!yearsSeen.Add(quote.Years))
                return new CurveError(CurveErrorKind.DuplicateYear, $"Year {quote.Years} appears more than once.");
        }

        if (!yearsSeen.Contains(1))
            return new CurveError(CurveErrorKind.MissingYearOne, "There is no 1-year quote to start from.");

        return null;
    }

    private static CurveResult BuildInYearOrder(SwapQuote[] quotes, GapFill gapFill)
    {
        var factors = new double[quotes[^1].Years];
        var previousYear = 0;
        var sumOfEarlierFactors = 0.0;

        foreach (var quote in quotes)
        {
            var yearsToQuote = quote.Years - previousYear;
            var previousFactor = previousYear == 0 ? 1 : factors[previousYear - 1];

            var factor = yearsToQuote == 1
                ? GetSwapFactor(quote.Rate, sumOfEarlierFactors)
                : FindFactorAfterGap(quote.Rate, sumOfEarlierFactors, previousFactor, yearsToQuote, gapFill);

            if (!double.IsFinite(factor) || factor <= 0)
            {
                var earlierYears = quotes.TakeWhile(earlier => earlier.Years < quote.Years).Select(earlier => earlier.Years);
                var earlierText = earlierYears.Any() ? $"the earlier quotes (years {string.Join(", ", earlierYears)})" : "the earlier ones";
                return new CurveResult(null, new CurveError(
                    CurveErrorKind.InvalidFactor,
                    $"The {quote.Years}-year quote doesn't fit {earlierText}. No usable factor prices it back to 1."));
            }

            for (var step = 1; step < yearsToQuote; step++)
            {
                var filled = Fill(gapFill, previousFactor, factor, (double)step / yearsToQuote);
                factors[previousYear + step - 1] = filled;
                sumOfEarlierFactors += filled;
            }

            factors[quote.Years - 1] = factor;
            sumOfEarlierFactors += factor;
            previousYear = quote.Years;
        }

        var filledYears = Enumerable.Range(1, factors.Length).Except(quotes.Select(quote => quote.Years));
        return new CurveResult(new Curve(factors, [.. filledYears], gapFill), null);
    }

    private static double GetSwapFactor(double rate, double sumOfEarlierFactors) =>
        (1 - rate * sumOfEarlierFactors) / (1 + rate);

    // The filled years depend on the factor we are looking for, so guess it, price the quote,
    // and halve the range. Returns NaN if no factor works.
    private static double FindFactorAfterGap(
        double rate, double sumOfEarlierFactors, double previousFactor, int yearsToQuote, GapFill gapFill)
    {
        var low = 0.0;
        var high = 1.0;

        if (GetPriceError(low) >= 0)
            return double.NaN;

        // Negative rates can need a factor above 1.
        while (GetPriceError(high) < 0)
        {
            high *= 2;
            if (double.IsInfinity(high))
                return double.NaN;
        }

        for (var i = 0; i < HalvingSteps; i++)
        {
            var middle = (low + high) / 2;
            if (GetPriceError(middle) < 0)
                low = middle;
            else
                high = middle;
        }

        // Extreme quotes can need a factor that a double can't hold.
        return Math.Abs(GetPriceError(high)) <= PriceTolerance ? high : double.NaN;

        double GetPriceError(double guess)
        {
            var sumOfFactors = sumOfEarlierFactors;
            for (var step = 1; step <= yearsToQuote; step++)
                sumOfFactors += Fill(gapFill, previousFactor, guess, (double)step / yearsToQuote);

            return rate * sumOfFactors + guess - 1;
        }
    }

    // Position is how far across the gap we are: 0 at the start, 1 at the end.
    private static double Fill(GapFill gapFill, double start, double end, double position) =>
        gapFill switch
        {
            GapFill.LogLinear => start * Math.Pow(end / start, position),
            GapFill.Linear => start + (end - start) * position,
            _ => throw new ArgumentOutOfRangeException(nameof(gapFill), gapFill, "Unknown way to fill a gap.")
        };
}
