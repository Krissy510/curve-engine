namespace CurveEngine.Live;

public enum RestoreErrorKind
{
    FileMissing,
    FileCorrupt,
    UnsupportedFormat,
    WrongCurrency,   // the file was saved for another currency (returned by LiveCurve.Restore)
    CurveFailed   // the saved quotes no longer build a curve (returned by LiveCurve.Restore)
}

/// <summary>Why a snapshot file could not be restored. CurveError is set only for CurveFailed.</summary>
public sealed record RestoreError(RestoreErrorKind Kind, string Message, CurveError? CurveError = null);
