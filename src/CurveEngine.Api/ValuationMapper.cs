namespace CurveEngine.Api;

public static class ValuationMapper
{
    public static IReadOnlyList<SwapQuote> ToQuotes(ValuationRequest request) =>
        [.. request.Quotes!.Select(q => new SwapQuote(q.Years!.Value, q.Rate!.Value))];

    public static Swap ToSwap(ValuationRequest request) =>
        new(request.Swap!.Years!.Value, request.Swap.FixedRate!.Value, request.Swap.Amount!.Value);

    public static GapFill ToGapFill(ValuationRequest request) =>
        request.GapFill == "linear" ? GapFill.Linear : GapFill.LogLinear;

    public const string UnrepresentableKind = "UnrepresentableCurve";

    /// <summary>
    /// Returns null when a number cannot go on the wire: the library can return a zero factor for a gap-filled year
    /// (an underflow), which makes the zero rate infinite, and JSON cannot carry that.
    /// </summary>
    public static ValuationResponse? ToResponse(ValueOnQuotesResult result)
    {
        var curve = result.Curve!;
        var points = Enumerable.Range(1, curve.LastYear)
            .Select(year =>
            {
                var factor = curve.FactorAt(year);
                return new CurvePointDto(year, factor, ZeroRate(factor, year), !curve.FilledYears.Contains(year));
            })
            .ToList();

        var risks = result.Risks?.Select(r => new RiskDto(r.Years, r.ValueChange)).ToList();
        var allFinite = double.IsFinite(result.Value!.Value)
            && points.All(p => double.IsFinite(p.DiscountFactor) && p.DiscountFactor > 0 && double.IsFinite(p.ZeroRate))
            && (risks?.All(r => double.IsFinite(r.ValueChange)) ?? true);
        return allFinite ? new ValuationResponse(result.Value.Value, risks, points) : null;
    }

    public static ValuationErrorResponse UnrepresentableError() => new(
        "The curve could not be shown.",
        [new ErrorDto("curve", UnrepresentableKind,
            "A factor or rate on this curve is zero, too small or too large to show. Use less extreme quotes.", null)]);

    /// <summary>
    /// The annually compounded zero rate: the z where factor = 1 / (1 + z)^years.
    /// A factor above 1 gives a negative rate. See docs/curve-maths.md.
    /// </summary>
    public static double ZeroRate(double discountFactor, int years)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(years, 1);
        return Math.Pow(discountFactor, -1.0 / years) - 1;
    }

    /// <summary>
    /// Maps the library's error to the wire. The library gives no row number, so the Api works one out
    /// only where the rule is simple: for DuplicateYear it is the later of the two rows.
    /// </summary>
    public static ValuationErrorResponse ToErrorResponse(ValueOnQuotesResult result, ValuationRequest request)
    {
        if (result.CurveError is { } curveError)
        {
            int? index = curveError.Kind == CurveErrorKind.DuplicateYear ? LaterDuplicateIndex(request.Quotes!) : null;
            return new ValuationErrorResponse(
                "The curve could not be built.",
                [new ErrorDto("curve", curveError.Kind.ToString(), curveError.Message, index)]);
        }

        var swapError = result.SwapError!;
        return new ValuationErrorResponse(
            "The swap could not be valued.",
            [new ErrorDto("swap", swapError.Kind.ToString(), swapError.Message, null)]);
    }

    public static string ErrorKind(ValueOnQuotesResult result) =>
        result.CurveError?.Kind.ToString() ?? result.SwapError?.Kind.ToString() ?? "";

    private static int? LaterDuplicateIndex(List<QuoteDto> quotes)
    {
        var seen = new HashSet<int>();
        for (var i = 0; i < quotes.Count; i++)
            if (!seen.Add(quotes[i].Years!.Value))
                return i;
        return null;
    }
}
