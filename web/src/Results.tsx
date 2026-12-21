import { useEffect, useLayoutEffect, useRef, useState, type PointerEvent } from "react";
import type { CurvePoint, Outcome } from "./api";
import { toPercent } from "./api";
import { currencySymbol, money, percent } from "./format";
import { annuity, parRate, verdict, type Verdict } from "./swap";

interface SwapInfo {
  years: number;
  fixedRate: number;
  amount: number;
}

/** Everything on the right: who gains, the chart, then the risk and curve tables. Or the error banner. */
export function Results({ outcome, swap, currency }: { outcome: Outcome; swap: SwapInfo; currency: string }) {
  if (outcome.type === "failure") {
    return <p className="banner">{outcome.message}</p>;
  }
  if (outcome.type === "ruleError") {
    return (
      <div className="banner">
        {outcome.errors.map((error, i) => (
          <p key={i}>{error.message}</p>
        ))}
      </div>
    );
  }

  const { value, risks, curve } = outcome.valuation;
  const total = (risks ?? []).reduce((sum, risk) => sum + risk.valueChange, 0);
  return (
    <div className="stack">
      <WhoGains value={value} swap={swap} curve={curve} currency={currency} />

      <section className="panel">
        <h2>Zero rate by year (annual compounding)</h2>
        <ZeroRateChart curve={curve} />
      </section>

      <div className="tables">
        {risks && (
          <section className="panel">
            <h2>Risk by quote (DV01)</h2>
            <p className="note">Value change in {currency} if a quote rises 1 bp (0.01%).</p>
            <div className="scroll">
              <table className="compact">
                <thead>
                  <tr>
                    <th scope="col">Quote</th>
                    <th scope="col" className="num">
                      Pay fixed
                    </th>
                    <th scope="col" className="num">
                      Receive fixed
                    </th>
                  </tr>
                </thead>
                <tbody>
                  {risks.map((risk) => (
                    <tr key={risk.years}>
                      <td>{risk.years}Y</td>
                      <td className={`num ${verdict(risk.valueChange, currency)}`}>
                        {money(risk.valueChange, currency)}
                      </td>
                      <td className={`num ${verdict(-risk.valueChange, currency)}`}>
                        {money(-risk.valueChange, currency)}
                      </td>
                    </tr>
                  ))}
                </tbody>
                <tfoot>
                  <tr>
                    <th scope="row">Total (unrounded)</th>
                    <td className={`num ${verdict(total, currency)}`}>{money(total, currency)}</td>
                    <td className={`num ${verdict(-total, currency)}`}>{money(-total, currency)}</td>
                  </tr>
                </tfoot>
              </table>
            </div>
          </section>
        )}

        <section className="panel">
          <h2>Curve</h2>
          <p className="note">
            Discount factor: what {currencySymbol(currency)}1 paid that year is worth today.
          </p>
          <div className="scroll">
            <CurveTable curve={curve} />
          </div>
        </section>
      </div>
    </div>
  );
}

const WORD: Record<Verdict, string> = { gain: "Gains", lose: "Loses", even: "Even" };
const OPPOSITE: Record<Verdict, Verdict> = { gain: "lose", lose: "gain", even: "even" };

/** A rate as percent() shows it at the given decimals, read back as a number. */
const shownPercent = (value: number, digits: number) => Number(percent(value, digits).replace(/[,%]/g, ""));

/**
 * The headline: who is in the money at today's curve. Both sides are shown, the winner first in green, the other in red.
 * The words carry the meaning too. The value is for the fixed payer, so a gain there means "pay fixed" is in the money.
 */
function WhoGains({
  value,
  swap,
  curve,
  currency,
}: {
  value: number;
  swap: SwapInfo;
  curve: CurvePoint[];
  currency: string;
}) {
  const result = verdict(value, currency);
  const par = parRate(curve, swap.years);
  const sum = annuity(curve, swap.years);
  const fixed = percent(toPercent(swap.fixedRate));
  const gap = par === null ? null : swap.fixedRate - par;
  const gapBp = gap === null ? null : Math.round(gap * 10000);
  // The row subtracts the shown rates. Use enough decimals that the shown difference matches the real one, so the
  // row never reads "4% - 4%" beside a value.
  // Both rates go through toPercent, so they are cleaned the same way before they are shown.
  const parPercent = par === null ? 0 : toPercent(par);
  const fixedPercent = toPercent(swap.fixedRate);
  const realGap = parPercent - fixedPercent;
  const digits =
    [4, 6, 8].find((d) => {
      // Compare with the rates as percent() shows them, not as toFixed() rounds them.
      const shown = shownPercent(parPercent, d) - shownPercent(fixedPercent, d);
      return Math.abs(shown - realGap) <= 0.5 * 10 ** -d && !(shown === 0 && Math.abs(realGap) > 1e-12);
    }) ?? 10;
  // The notional as typed, never rounded to a whole dollar or to a fixed number of decimals, so a tiny one is still readable.
  const notional = `${currencySymbol(currency)}${swap.amount.toLocaleString("en-US", { maximumSignificantDigits: 15 })}`;
  const parShown = par === null ? "" : percent(parPercent, digits);
  const fixedShown = percent(fixedPercent, digits);
  const better =
    result === "gain"
      ? "Pay fixed"
      : result === "lose"
        ? "Receive fixed"
        : `Neither, the value is ${money(0, currency)}`;
  // The winner is always on top. When the swap is fair, or pay fixed wins, pay fixed comes first.
  const sides = [
    { kind: result, who: "Pay fixed", detail: `pay ${fixed}, receive floating`, amount: value },
    {
      kind: OPPOSITE[result],
      who: "Receive fixed",
      detail: `receive ${fixed}, pay floating`,
      amount: -value,
    },
  ];
  if (result === "lose") sides.reverse();
  return (
    <section className="panel">
      <div className="panel-head">
        <h2>Who is in the money</h2>
        <span className="note">
          Calculated in {currency} ({currencySymbol(currency)})
        </span>
      </div>
      <p className="take">
        In the money today: <strong>{better}</strong>
      </p>
      <div className="sides">
        {sides.map((side) => (
          <Side key={side.who} {...side} currency={currency} />
        ))}
      </div>
      <dl className="stats">
        <div>
          <dt>Par swap rate ({swap.years}Y)</dt>
          <dd>{par === null ? "n/a" : percent(toPercent(par))}</dd>
        </div>
        <div>
          <dt>Fixed rate</dt>
          <dd>{fixed}</dd>
        </div>
        <div>
          <dt>Fixed vs par</dt>
          <dd>
            {gapBp === null
              ? "n/a"
              : gapBp === 0
                ? result === "even" && Math.abs(gap ?? 0) < 1e-9
                  ? "At par"
                  : "Within 0.5 bp of par"
                : `${Math.abs(gapBp)} bp ${gapBp > 0 ? "above" : "below"}`}
          </dd>
        </div>
      </dl>
      {par !== null && sum !== null && (
        <>
          <p className="sum">
            <span className="sum-rule">
              <span className="rule-label">
                <span className="lead">Pay fixed value =</span>
                <span className="tail">= Pay fixed value</span>
              </span>{" "}
              <span className="term">notional</span> <span className="term">× (par - fixed)</span>{" "}
              <span className="term">× annuity</span>
            </span>
            <span className="sum-arrow" aria-hidden="true">
              <span className="arrow-desktop">→</span>
              <svg
                className="arrow-phone"
                width="20"
                height="20"
                viewBox="0 0 20 20"
                fill="none"
                stroke="currentColor"
                strokeWidth="2"
                strokeLinecap="round"
                strokeLinejoin="round"
              >
                <path d="M10 3v13M4.5 11L10 16.5 15.5 11" />
              </svg>
              <span className="arrow-cap">with today's numbers</span>
            </span>
            <span className="sum-calc">
              <span className="term">{notional}</span>{" "}
              <span className="term">
                × ({parShown} - {fixedShown})
              </span>{" "}
              <span className="term">× {sum.toFixed(4)}</span>{" "}
              <span className="term total">
                ≈ <strong className={result}>{money(value, currency)}</strong>
              </span>
            </span>
          </p>
          <p className="note">
            Annuity: today's value of $1 paid each year of the swap (the yearly discount factors, added up).
            The value comes from unrounded numbers.
          </p>
        </>
      )}
      <p className="note">
        Today's mark to market on this one curve. Not a forecast, and not a profit that has been paid.
      </p>
    </section>
  );
}

function Side(props: { kind: Verdict; who: string; detail: string; amount: number; currency: string }) {
  return (
    <div className={`side ${props.kind}`}>
      <div>
        <strong>{props.who}</strong>
        <span className="detail">{props.detail}</span>
      </div>
      <div className="result">
        <span className="word">{WORD[props.kind]}</span>
        <span className="value">{money(props.amount, props.currency)}</span>
      </div>
    </div>
  );
}

function CurveTable({ curve }: { curve: CurvePoint[] }) {
  return (
    <table>
      <thead>
        <tr>
          <th scope="col">Year</th>
          <th scope="col" className="num">
            Discount factor
          </th>
          <th scope="col" className="num">
            Zero rate
          </th>
          <th scope="col">Source</th>
        </tr>
      </thead>
      <tbody>
        {curve.map((point) => (
          <tr key={point.year}>
            <td>{point.year}</td>
            <td className="num">{point.discountFactor.toFixed(6)}</td>
            <td className="num">{percent(toPercent(point.zeroRate))}</td>
            <td>{point.quoted ? "quoted" : "filled"}</td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}

/** Pixels the tooltip needs above a dot: its two lines, its padding and the gap. */
const TIP_ROOM = 64;

// A small SVG line chart. Quoted years are solid dots on solid lines. Filled years are hollow dots on dashed lines,
// so colour is not the only signal. The curve numbers (a table) are the text version of the same data.
function ZeroRateChart({ curve }: { curve: CurvePoint[] }) {
  const [hover, setHover] = useState<number | null>(null);
  // Rendered pixels per chart unit, so the tooltip (sized in CSS pixels) knows how much room there is above a dot.
  const [scale, setScale] = useState(1);
  // After a rotation or a width change the room above a dot has changed, so drop the tooltip until the next tap.
  useEffect(() => {
    // Only a width change matters. A phone's address bar showing or hiding changes just the height.
    let width = window.innerWidth;
    const clear = () => {
      if (window.innerWidth === width) return;
      width = window.innerWidth;
      setHover(null);
    };
    window.addEventListener("resize", clear);
    return () => window.removeEventListener("resize", clear);
  }, []);
  const left = 80;
  const right = 628;
  const top = 14;
  const bottom = 186;
  const percents = curve.map((p) => p.zeroRate * 100);
  const spread = Math.max(...percents) - Math.min(...percents);
  const pad = Math.max(spread * 0.2, 0.05);
  const low = Math.min(...percents) - pad;
  const high = Math.max(...percents) + pad;

  const x = (index: number) =>
    curve.length === 1 ? (left + right) / 2 : left + (index / (curve.length - 1)) * (right - left);
  const y = (percent: number) => bottom - ((percent - low) / (high - low)) * (bottom - top);
  const ticks = [low, (low * 2 + high) / 3, (low + high * 2) / 3, high];
  const labelEvery = Math.max(1, Math.ceil(curve.length / 12));

  // Find the year nearest to the mouse or finger, in the chart's own 640 wide units.
  const track = (event: PointerEvent<SVGSVGElement>) => {
    // A second finger (a pinch) is not a tap: only the first pointer moves the preview.
    if (!event.isPrimary) return;
    const box = event.currentTarget.getBoundingClientRect();
    const px = ((event.clientX - box.left) / box.width) * 640;
    let nearest = 0;
    for (let i = 1; i < curve.length; i++) {
      if (Math.abs(x(i) - px) < Math.abs(x(nearest) - px)) nearest = i;
    }
    setScale(box.width / 640);
    setHover(nearest);
  };
  // A touch that turns into a scroll or pinch is cancelled by the browser. It was not a tap, so put the old year back.
  const before = useRef<number | null>(null);
  const hovered = hover === null ? null : (curve[hover] ?? null);
  // The tooltip is an HTML box laid over the chart, so its text stays the same size on a phone.
  // It sits above the dot, or below it when there is not enough room above, so it never covers the dot or the heading.
  const dotY = hovered === null ? 0 : y(hovered.zeroRate * 100);
  const tipBelow = dotY * scale < TIP_ROOM;
  // Centre the tooltip on its dot, and shift it only as far as needed to stay inside the plot (its real width is measured).
  const tipRef = useRef<HTMLDivElement>(null);
  const [tipWidth, setTipWidth] = useState(0);
  useLayoutEffect(() => {
    if (tipRef.current) setTipWidth(tipRef.current.offsetWidth);
  }, [hover, scale]);
  const plotWidth = 640 * scale;
  const half = Math.min(tipWidth / 2, plotWidth / 2);
  const tipLeft = hover === null ? 0 : Math.min(Math.max(x(hover) * scale, half), plotWidth - half);

  return (
    <figure className="chart">
      <div className="plot">
        <svg
          viewBox="0 0 640 240"
          width="100%"
          role="img"
          aria-label="Zero rate by year. The same numbers are in the Curve table below."
          onPointerMove={track}
          onPointerDown={(event) => {
            if (event.isPrimary) before.current = hover;
            track(event);
          }}
          onPointerCancel={(event) => {
            if (event.isPrimary) setHover(before.current);
          }}
          onPointerLeave={(event) => {
            // A finger lifting is not leaving: on touch the tooltip stays until the next tap. A mouse or pen leaving clears it.
            if (event.pointerType !== "touch") setHover(null);
          }}
        >
          <title>Zero rate by year</title>
          {ticks.map((tick, i) => (
            <g key={i}>
              <line x1={left} x2={right} y1={y(tick)} y2={y(tick)} className="grid-line" />
              <text x={left - 8} y={y(tick) + 4} textAnchor="end" className="axis">
                {percent(tick, 2)}
              </text>
            </g>
          ))}
          {curve.map((point, i) =>
            i % labelEvery === 0 ? (
              <text key={point.year} x={x(i)} y={208} textAnchor="middle" className="axis">
                {point.year}
              </text>
            ) : null,
          )}
          <text x={(left + right) / 2} y={236} textAnchor="middle" className="axis">
            Years
          </text>
          <text
            transform={`rotate(-90 12 ${(top + bottom) / 2})`}
            x={12}
            y={(top + bottom) / 2}
            textAnchor="middle"
            className="axis y-title"
          >
            Zero rate (%)
          </text>
          {curve.slice(1).map((point, i) => {
            const before = curve[i]!;
            const filled = !before.quoted || !point.quoted;
            return (
              <line
                key={point.year}
                x1={x(i)}
                y1={y(before.zeroRate * 100)}
                x2={x(i + 1)}
                y2={y(point.zeroRate * 100)}
                className="line"
                strokeDasharray={filled ? "5 4" : undefined}
              />
            );
          })}
          {hover !== null && hovered && (
            <line x1={x(hover)} x2={x(hover)} y1={top} y2={bottom} className="guide" />
          )}
          {curve.map((point, i) => (
            <circle
              key={point.year}
              cx={x(i)}
              cy={y(point.zeroRate * 100)}
              r={i === hover ? 8 : 5}
              className={`${point.quoted ? "dot" : "dot hollow"} chart-dot`}
            />
          ))}
        </svg>
        {hover !== null && hovered && (
          <div
            aria-hidden="true"
            ref={tipRef}
            className={tipBelow ? "tip below" : "tip"}
            style={{ left: `${tipLeft}px`, top: `${(dotY / 240) * 100}%` }}
          >
            <span>{`Year ${hovered.year} (${hovered.quoted ? "quoted" : "filled"})`}</span>
            <strong>{`Zero rate ${percent(toPercent(hovered.zeroRate))}`}</strong>
          </div>
        )}
      </div>
      <figcaption>
        <ul className="legend">
          <li>
            <svg width="32" height="12" aria-hidden="true">
              <line x1="0" y1="6" x2="32" y2="6" className="line" />
              <circle cx="16" cy="6" r="4" className="dot" />
            </svg>
            Quoted year
          </li>
          <li>
            <svg width="32" height="12" aria-hidden="true">
              <line x1="0" y1="6" x2="32" y2="6" className="line" strokeDasharray="5 4" />
              <circle cx="16" cy="6" r="4" className="dot hollow" />
            </svg>
            Filled year
          </li>
        </ul>
        <p className="note">Zero rates, not your typed swap rates. The y axis does not start at 0.</p>
      </figcaption>
    </figure>
  );
}
