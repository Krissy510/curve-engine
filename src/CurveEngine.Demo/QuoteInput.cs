using System.Globalization;

namespace CurveEngine.Demo;

/// <summary>Parse always sets exactly one of these.</summary>
public sealed record QuoteInputResult(SwapQuote? Quote, string? Error);

/// <summary>ParseAmount always sets exactly one of these.</summary>
public sealed record AmountInputResult(double? Amount, string? Error);

/// <summary>ParseSwap always sets exactly one of these.</summary>
public sealed record SwapInputResult(Swap? Swap, string? Error);

public static class QuoteInput
{
    /// <summary>
    /// Turns what a person typed into a swap. A blank answer keeps that part of the current swap.
    /// Years and the rate (in percent, such as 3.9) are read like a quote, the amount like <see cref="ParseAmount"/>.
    /// Only typos are errors. A swap that does not fit the curve is left for the swap value to explain.
    /// </summary>
    public static SwapInputResult ParseSwap(Swap current, string? yearText, string? percentText, string? amountText)
    {
        ArgumentNullException.ThrowIfNull(current);

        var years = current.Years;
        var rate = current.FixedRate;
        var amount = current.Amount;

        var yearTyped = !string.IsNullOrWhiteSpace(yearText);
        var rateTyped = !string.IsNullOrWhiteSpace(percentText);
        if (yearTyped || rateTyped)
        {
            // A blank part is parsed as a placeholder and then ignored, so the old value is kept exactly, with no round trip through percent.
            var parsed = Parse(yearTyped ? yearText : "1", rateTyped ? percentText : "0");
            if (parsed.Quote is null)
                return new SwapInputResult(null, parsed.Error);

            if (yearTyped)
                years = parsed.Quote.Years;
            if (rateTyped)
                rate = parsed.Quote.Rate;
        }

        if (!string.IsNullOrWhiteSpace(amountText))
        {
            var parsedAmount = ParseAmount(amountText);
            if (parsedAmount.Amount is null)
                return new SwapInputResult(null, parsedAmount.Error);

            amount = parsedAmount.Amount.Value;
        }

        return new SwapInputResult(current with { Years = years, FixedRate = rate, Amount = amount }, null);
    }

    /// <summary>
    /// Turns what a person typed into a swap amount in dollars. "$5,000,000" and "5000000" both work. At most one leading "$" is allowed.
    /// Every comma is dropped, so a decimal comma ("5,5") is read as 55. The amount must be above zero. A negative amount would only flip the sign of the value.
    /// </summary>
    public static AmountInputResult ParseAmount(string? text)
    {
        // Only one leading "$" is dropped. Any other "$" is left for TryParse to reject.
        var cleaned = text?.Trim();
        if (cleaned is not null && cleaned.StartsWith('$'))
            cleaned = cleaned[1..];
        cleaned = cleaned?.Replace(",", "");
        if (!decimal.TryParse(cleaned, NumberStyles.Float, CultureInfo.InvariantCulture, out var amount))
            return new AmountInputResult(null, $"'{text}' is not an amount. Type dollars, such as 5000000.");

        if (amount <= 0)
            return new AmountInputResult(null, "The amount must be above zero.");

        return new AmountInputResult((double)amount, null);
    }

    /// <summary>
    /// Turns what a person typed into a quote. The rate is typed in percent, so "3.9" becomes 0.039.
    /// Only typos are errors here. A valid number that makes a bad quote, such as year 0 or 150%,
    /// is passed on so the live curve can reject it with its own reason.
    /// </summary>
    public static QuoteInputResult Parse(string? yearText, string? percentText)
    {
        if (!int.TryParse(yearText?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var years))
            return new QuoteInputResult(null, $"'{yearText}' is not a whole number of years.");

        var percent = percentText?.Trim().TrimEnd('%');
        if (!decimal.TryParse(percent, NumberStyles.Float, CultureInfo.InvariantCulture, out var rateInPercent))
            return new QuoteInputResult(null, $"'{percentText}' is not a rate. Type it in percent, such as 3.9.");

        // Decimal keeps 3.9 / 100 as exactly 0.039.
        return new QuoteInputResult(new SwapQuote(years, (double)(rateInPercent / 100m)), null);
    }
}
