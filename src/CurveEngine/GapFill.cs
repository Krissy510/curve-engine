namespace CurveEngine;

/// <summary>How to fill the years between two quotes.</summary>
public enum GapFill
{
    /// <summary>The same yearly rate across the gap.</summary>
    LogLinear,

    /// <summary>A straight line between the factors.</summary>
    Linear
}
