namespace CurveEngine.Live;

/// <summary>
/// One of the supported currencies: USD, EUR, JPY or GBP. Made only through <see cref="Parse"/>, which
/// upper-cases the name, so "usd" and "USD" are the same currency. The default value is not a currency.
/// </summary>
public readonly record struct Currency
{
    private Currency(string code) => Code = code;

    /// <summary>The upper-case name, or null for the default value.</summary>
    public string Code { get; }

    public static readonly Currency USD = new("USD");
    public static readonly Currency EUR = new("EUR");
    public static readonly Currency JPY = new("JPY");
    public static readonly Currency GBP = new("GBP");

    public static IReadOnlyList<Currency> All { get; } = [USD, EUR, JPY, GBP];

    /// <summary>A blank or unsupported name throws, because that is a bug in the caller.</summary>
    public static Currency Parse(string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        return TryParse(text, out var currency)
            ? currency
            : throw new ArgumentException($"'{text}' is not a supported currency (USD, EUR, JPY, GBP).", nameof(text));
    }

    public static bool TryParse(string? text, out Currency currency)
    {
        var code = text?.Trim().ToUpperInvariant();
        foreach (var candidate in All)
        {
            if (candidate.Code == code)
            {
                currency = candidate;
                return true;
            }
        }
        currency = default;
        return false;
    }

    public override string ToString() => Code ?? "";
}
