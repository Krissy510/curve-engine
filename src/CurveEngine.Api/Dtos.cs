using System.Text.Json.Serialization;

namespace CurveEngine.Api;

// Wire types. They are separate from the library types, so a rename in the library
// cannot change the JSON. Rates are fractions (0.03 is 3%).

public sealed record QuoteDto(int? Years, double? Rate);

public sealed record SwapDto(int? Years, double? FixedRate, double? Amount);

public sealed record ValuationRequest
{
    public List<QuoteDto>? Quotes { get; init; }
    public SwapDto? Swap { get; init; }
    public string? GapFill { get; init; }
    public bool? IncludeRisk { get; init; }
}

public sealed record RiskDto(int Years, double ValueChange);

public sealed record CurvePointDto(int Year, double DiscountFactor, double ZeroRate, bool Quoted);

public sealed record ValuationResponse(
    double Value,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] List<RiskDto>? Risks,
    List<CurvePointDto> Curve);

public sealed record ErrorDto(
    string Source,
    string Kind,
    string Message,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Index);

public sealed record ValuationErrorResponse(string Message, List<ErrorDto> Errors);

public sealed record QuoteOutDto(int Years, double Rate);

public sealed record CurrencyDto(
    string Currency,
    int Version,
    bool Faulted,
    string? Fault,
    List<QuoteOutDto> Quotes,
    List<CurvePointDto> Curve);

public sealed record BookResponse(List<CurrencyDto> Currencies);
