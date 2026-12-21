using CurveEngine.Live;

namespace CurveEngine.Api;

public static class BookMapper
{
    public static BookResponse ToResponse(CurveBook book)
    {
        var entries = new List<CurrencyDto>();
        foreach (var currency in BookSeed.Order)
        {
            if (!book.TryGet(currency, out var status))
                continue;
            entries.Add(ToDto(currency, status));
        }
        return new BookResponse(entries);
    }

    private static CurrencyDto ToDto(Currency currency, CurveStatus status)
    {
        var curve = status.Snapshot.Curve;
        var points = Enumerable.Range(1, curve.LastYear)
            .Select(year =>
            {
                var factor = curve.FactorAt(year);
                return new CurvePointDto(year, factor, ValuationMapper.ZeroRate(factor, year), !curve.FilledYears.Contains(year));
            })
            .ToList();

        return new CurrencyDto(
            currency.Code,
            status.Snapshot.Version,
            status.Fault is not null,
            status.Fault is null ? null : $"{status.Fault.GetType().Name}: {status.Fault.Message}",
            [.. status.Snapshot.Quotes.Select(q => new QuoteOutDto(q.Years, q.Rate))],
            points);
    }
}
