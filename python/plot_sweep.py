"""Check the engine's JSON file, then plot swap value against the 5-year rate.

All quotes are synthetic. Usage: python plot_sweep.py chart.json [chart.png]
The checks use only the standard library. matplotlib is needed only to draw.
"""
import json
import math
import sys


def par_rate(factors, years):
    """The fixed rate that makes a swap of this length worth nothing: (1 - D_n) / (D_1 + ... + D_n)."""
    return (1 - factors[years]) / sum(factors[y] for y in range(1, years + 1))


def bootstrap(quotes, last_year):
    """Build D_1, D_2, ... straight from the quotes, with no gap to fill: D_n = (1 - s_n * sum of earlier D) / (1 + s_n)."""
    factors = {}
    for year in range(1, last_year + 1):
        rate = quotes[year]
        factors[year] = (1 - rate * sum(factors.values())) / (1 + rate)
    return factors


def swap_value(swap, factors):
    return swap["amount"] * (1 - factors[swap["years"]] - swap["fixedRate"] * sum(factors[y] for y in range(1, swap["years"] + 1)))


def non_finite(value, path="data"):
    """Paths of every NaN or infinity in the file. Python reads 1e400 as infinity, and every comparison with NaN is False, so these would slip past the checks."""
    if isinstance(value, float):
        return [] if math.isfinite(value) else [path]
    if isinstance(value, dict):
        return [bad for k, v in value.items() for bad in non_finite(v, f"{path}.{k}")]
    if isinstance(value, list):
        return [bad for i, v in enumerate(value) for bad in non_finite(v, f"{path}[{i}]")]
    return []


def check(data):
    """Recalculate in Python and compare with the engine. Returns a list of problems.

    Rates are compared to 1e-9 (a hundred-thousandth of a basis point) and dollars to $0.01 (a cent on $10 million).
    """
    bad = non_finite(data)
    if bad:
        return [f"{path} is not a finite number" for path in bad]

    factors = {p["year"]: p["factor"] for p in data["curve"]}
    curve_years = [p["year"] for p in data["curve"]]
    quote_years = [q["years"] for q in data["quotes"]]
    quotes = {q["years"]: q["rate"] for q in data["quotes"]}
    swap = data["swap"]
    problems = []

    # 0. The file must be what the checks assume: no repeated quote year (a dict would drop one unchecked),
    # quotes for years 1 to 3 (Python rebuilds those) and for the swept year, a factor for every year the checks look up, and every factor above zero (a discount factor is what $1 later is worth today).
    repeated = sorted({y for y in quote_years if quote_years.count(y) > 1})
    repeated_curve = sorted({y for y in curve_years if curve_years.count(y) > 1})
    missing = [y for y in (1, 2, 3, data["sweep"]["quoteYears"]) if y not in quotes]
    no_factor = [y for y in range(1, max(quote_years + [swap["years"]]) + 1) if y not in factors]
    not_positive = sorted(y for y, f in factors.items() if f <= 0)
    if not_positive:
        problems.append(f"the curve has a discount factor that is zero or negative for years: {not_positive}")
    if repeated:
        problems.append(f"repeated quote years: {repeated}")
    if repeated_curve:
        problems.append(f"repeated curve years: {repeated_curve}")
    if missing:
        problems.append(f"missing quotes for years: {missing}")
    if no_factor:
        problems.append(f"the curve has no factor for years: {no_factor}")
    if problems:
        return problems

    # 1. Round trip: each quote must price back from the curve. This only proves the curve fits the quotes.
    for years, rate in quotes.items():
        if abs(par_rate(factors, years) - rate) > 1e-9:
            problems.append(f"{years}Y: the curve gives {par_rate(factors, years):.6%}, the quote is {rate:.6%}")

    # 2. Independent: years 1 to 3 have a quote each, so Python can build them itself and compare the factors.
    for year, factor in bootstrap(quotes, 3).items():
        if abs(factor - factors[year]) > 1e-12:
            problems.append(f"year {year}: Python's factor {factor:.12f}, the engine's {factors[year]:.12f}")

    # 3. The engine's swap value at the starting 5Y quote must equal Python's value from the same curve.
    start = [p for p in data["sweep"]["points"] if abs(p["rate"] - quotes[data["sweep"]["quoteYears"]]) < 1e-12]
    if not start:
        problems.append("the sweep has no point at the starting quote")
    elif abs(start[0]["value"] - swap_value(swap, factors)) > 0.01:
        problems.append(f"swap value: the engine says {start[0]['value']:.2f}, Python says {swap_value(swap, factors):.2f}")

    # 4. Paying fixed gains as the rate rises (a flat step is allowed, a fall is not).
    rates = [p["rate"] for p in data["sweep"]["points"]]
    if any(later <= earlier for earlier, later in zip(rates, rates[1:])):
        problems.append("the sweep rates do not increase")
        return problems
    values = [p["value"] for p in data["sweep"]["points"]]
    for i in range(1, len(values)):
        if values[i] < values[i - 1] - 1e-6:
            problems.append(f"the value falls between sweep points {i - 1} and {i}")
    return problems


def plot(data, out):
    import matplotlib.pyplot as plt

    points = data["sweep"]["points"]
    swap = data["swap"]
    fig, ax = plt.subplots()
    ax.plot([p["rate"] * 100 for p in points], [p["value"] for p in points], marker="o")
    ax.axhline(0, color="grey", linewidth=0.8)
    ax.axvline(swap["fixedRate"] * 100, color="grey", linestyle="--", linewidth=0.8, label=f"swap fixed rate {swap['fixedRate']:.2%}")
    ax.set_xlabel("5-year swap rate (%)")
    ax.set_ylabel("Swap value ($)")
    ax.set_title(f"{swap['years']}-year pay-fixed swap, ${swap['amount']:,.0f} (synthetic quotes)")
    ax.legend()
    fig.savefig(out, dpi=150, bbox_inches="tight")


if __name__ == "__main__":
    if len(sys.argv) not in (2, 3):
        sys.exit(__doc__)
    with open(sys.argv[1]) as f:
        data = json.load(f)
    try:
        problems = check(data)
    except (KeyError, TypeError, ValueError, ZeroDivisionError, StopIteration) as error:
        problems = [f"the file is not shaped as expected: {type(error).__name__} {error}"]
    for p in problems:
        print("CHECK FAILED:", p)
    if problems:
        sys.exit(1)
    print("Checks passed: quotes price back from the curve, years 1 to 3 rebuilt in Python match, the swap value matches, and the value rises.")
    plot(data, sys.argv[2] if len(sys.argv) == 3 else "sweep.png")
