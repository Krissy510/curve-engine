namespace CurveEngine.Api;

/// <summary>
/// Checks run before the library, so a huge or odd request never reaches the maths.
/// The library has no cancellation, so these limits are the real protection.
/// Returns a plain message for HTTP 400, or null when the request is within limits.
/// </summary>
public static class ValuationLimits
{
    public const int MaxQuotes = 51;
    public const int MinYears = 1;
    public const int MaxYears = 51;
    public const int MaxBodyBytes = 16 * 1024;

    // Far outside any real rate or amount. The library applies its own, tighter rules and reports those as 422.
    public const double MaxAbsRate = 1_000;
    public const double MaxAbsAmount = 1e15;

    public static string? Check(ValuationRequest request)
    {
        if (request.Quotes is null)
            return "quotes is required.";
        if (request.Swap is null)
            return "swap is required.";
        if (request.Quotes.Count > MaxQuotes)
            return $"At most {MaxQuotes} quotes are allowed.";
        if (request.Quotes.Contains(null!))
            return "A quote is null.";

        for (var i = 0; i < request.Quotes.Count; i++)
        {
            var quote = request.Quotes[i];
            // A missing number must not turn into 0, so every field is required.
            if (quote.Years is null)
                return $"quotes[{i}].years is required.";
            if (quote.Rate is null)
                return $"quotes[{i}].rate is required.";
            if (quote.Years < MinYears || quote.Years > MaxYears)
                return $"Quote years must be from {MinYears} to {MaxYears}.";
            if (!IsSane(quote.Rate.Value, MaxAbsRate))
                return "A quote rate is not a usable number.";
        }

        var swap = request.Swap;
        if (swap.Years is null)
            return "swap.years is required.";
        if (swap.FixedRate is null)
            return "swap.fixedRate is required.";
        if (swap.Amount is null)
            return "swap.amount is required.";
        if (swap.Years < MinYears || swap.Years > MaxYears)
            return $"Swap years must be from {MinYears} to {MaxYears}.";
        if (!IsSane(swap.FixedRate.Value, MaxAbsRate))
            return "The swap fixed rate is not a usable number.";
        if (!IsSane(swap.Amount.Value, MaxAbsAmount))
            return "The swap amount is not a usable number.";

        if (request.GapFill is not (null or "logLinear" or "linear"))
            return "gapFill must be logLinear or linear.";

        return null;
    }

    private static bool IsSane(double value, double limit) => double.IsFinite(value) && Math.Abs(value) <= limit;
}
