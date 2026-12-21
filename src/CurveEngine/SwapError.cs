namespace CurveEngine;

public record SwapError(SwapErrorKind Kind, string Message);

public enum SwapErrorKind
{
    InvalidYears,
    InvalidRate,
    InvalidAmount,
    BeyondCurve,
    CurveFailed
}
