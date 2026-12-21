namespace CurveEngine;

public record CurveError(CurveErrorKind Kind, string Message);

public enum CurveErrorKind
{
    NoQuotes,
    InvalidRate,
    InvalidYear,
    DuplicateYear,
    MissingYearOne,
    InvalidFactor
}
