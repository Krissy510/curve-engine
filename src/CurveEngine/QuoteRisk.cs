namespace CurveEngine;

/// <summary>How much the swap value changes when this quote moves up by the bump. This is the DV01 when the bump is 1 basis point.</summary>
public record QuoteRisk(int Years, double ValueChange);
