namespace CurveEngine;

/// <summary>
/// A swap where you pay the fixed rate once a year and receive the floating rate.
/// The amount is never paid. It only sets the size of the payments.
/// </summary>
public record Swap(int Years, double FixedRate, double Amount)
{
    /// <summary>0.01%, written as a fraction.</summary>
    public const double BasisPoint = 0.0001;

    /// <summary>
    /// What the swap is worth today: the floating side minus the fixed side.
    /// Positive means the deal is better than the same deal at today's market price.
    /// </summary>
    public SwapResult Value(Curve curve)
    {
        ArgumentNullException.ThrowIfNull(curve);

        var error = FindBadSwap(curve.LastYear);
        if (error is not null)
            return new SwapResult(null, error);

        var sumOfFactors = 0.0;
        for (var year = 1; year <= Years; year++)
            sumOfFactors += curve.FactorAt(year);

        var floatingSide = 1 - curve.FactorAt(Years);
        var value = Amount * (floatingSide - FixedRate * sumOfFactors);

        return double.IsFinite(value)
            ? new SwapResult(value, null)
            : new SwapResult(null, new SwapError(SwapErrorKind.InvalidAmount, "The value is too large for a double."));
    }

    /// <summary>
    /// For each quote, builds the curve again with only that quote moved up by the bump,
    /// and returns how much the swap value changed. Results are in year order.
    /// The curve is built first, so a bad quote list is reported before a bad swap.
    /// Rebuilding catches the years the quote moves without a quote of their own.
    /// </summary>
    public RiskResult RiskByQuote(
        IReadOnlyList<SwapQuote> quotes, GapFill gapFill = GapFill.LogLinear, double bump = BasisPoint)
    {
        ArgumentNullException.ThrowIfNull(quotes);
        if (!double.IsFinite(bump))
            throw new ArgumentOutOfRangeException(nameof(bump), bump, "The bump must be a number.");

        var baseValue = BuildAndValue(quotes, gapFill, "The curve");
        if (baseValue.Error is not null)
            return new RiskResult(null, baseValue.Error);

        var baseline = baseValue.Value!.Value;
        var sorted = quotes.OrderBy(quote => quote.Years).ToArray();
        var risks = new List<QuoteRisk>();
        for (var i = 0; i < sorted.Length; i++)
        {
            var bumped = sorted.ToArray();
            bumped[i] = sorted[i] with { Rate = sorted[i].Rate + bump };

            var bumpedValue = BuildAndValue(bumped, gapFill, $"The curve with the {sorted[i].Years}-year quote moved");
            if (bumpedValue.Error is not null)
                return new RiskResult(null, bumpedValue.Error);

            var change = bumpedValue.Value!.Value - baseline;
            if (!double.IsFinite(change))
                return new RiskResult(null, new SwapError(
                    SwapErrorKind.InvalidAmount,
                    $"The change for the {sorted[i].Years}-year quote is too large for a double."));

            risks.Add(new QuoteRisk(sorted[i].Years, change));
        }

        return new RiskResult(risks, null);
    }

    /// <summary>
    /// Builds a curve from the quotes given, values this swap on it
    /// and, if asked, works out the risk by quote. It touches no live curve and keeps nothing.
    /// The curve is built first, so a bad quote list is reported as the curve's own error, rule name included.
    /// A bad swap is reported after that. If the risk step fails, the whole call fails, as in RiskByQuote.
    /// </summary>
    public ValueOnQuotesResult ValueOnQuotes(
        IReadOnlyList<SwapQuote> quotes, GapFill gapFill = GapFill.LogLinear, bool includeRisk = true)
    {
        ArgumentNullException.ThrowIfNull(quotes);

        var built = Curve.Build(quotes, gapFill);
        if (built.Curve is null)
            return new ValueOnQuotesResult(null, null, null, built.Error, null);

        var valued = Value(built.Curve);
        if (valued.Error is not null)
            return new ValueOnQuotesResult(null, null, null, null, valued.Error);

        IReadOnlyList<QuoteRisk>? risks = null;
        if (includeRisk)
        {
            var risk = RiskByQuote(quotes, gapFill);
            if (risk.Error is not null)
                return new ValueOnQuotesResult(null, null, null, null, risk.Error);
            risks = risk.Risks;
        }

        return new ValueOnQuotesResult(built.Curve, valued.Value, risks, null, null);
    }

    private SwapResult BuildAndValue(IReadOnlyList<SwapQuote> quotes, GapFill gapFill, string curveName)
    {
        var built = Curve.Build(quotes, gapFill);
        return built.Curve is null
            ? new SwapResult(null, new SwapError(SwapErrorKind.CurveFailed, $"{curveName} could not be built: {built.Error!.Message}"))
            : Value(built.Curve);
    }

    // Bad means: years below 1, a rate not between -1 and 1, an amount that is not a number,
    // or more years than the curve has. If several are true, the first in that order is returned.
    private SwapError? FindBadSwap(int lastCurveYear)
    {
        if (Years < 1)
            return new SwapError(SwapErrorKind.InvalidYears, $"The swap is for {Years} years. It must be at least 1.");

        // NaN fails this, because every comparison with NaN is false.
        if (!(FixedRate > -1 && FixedRate < 1))
            return new SwapError(
                SwapErrorKind.InvalidRate,
                $"The fixed rate is {FixedRate}. It must be between -1 and 1, so 3% is 0.03.");

        if (!double.IsFinite(Amount))
            return new SwapError(SwapErrorKind.InvalidAmount, $"The amount is {Amount}. It must be a number.");

        if (Years > lastCurveYear)
            return new SwapError(
                SwapErrorKind.BeyondCurve,
                $"The swap is for {Years} years but the curve stops at year {lastCurveYear}.");

        return null;
    }
}
