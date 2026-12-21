import { useEffect, useRef, useState } from "react";
import WhatIf from "./WhatIf";

const REPO_URL = "https://github.com/Krissy510/curve-engine";

// One entry per feature. A new page (for example the recorded bench tab) is one more line here.
const PAGES = [{ id: "whatif", label: "What-if", render: () => <WhatIf /> }];

type Theme = "light" | "dark";

function savedTheme(): string | null {
  try {
    const value = localStorage.getItem("theme");
    return value === "light" || value === "dark" ? value : null;
  } catch {
    return null; // Storage is blocked.
  }
}

export default function App() {
  const [pageId, setPageId] = useState(PAGES[0]!.id);
  // index.html has already chosen the theme (saved choice, else the system setting) before the first paint.
  const [theme, setTheme] = useState<Theme>(() =>
    document.documentElement.dataset.theme === "dark" ? "dark" : "light",
  );

  useEffect(() => {
    document.documentElement.dataset.theme = theme;
  }, [theme]);

  // Once the visitor has chosen (now, or on an earlier visit), the system setting is no longer followed.
  const chosen = useRef(savedTheme() !== null);
  useEffect(() => {
    const system = window.matchMedia("(prefers-color-scheme: dark)");
    const follow = (event: MediaQueryListEvent) => {
      if (!chosen.current) setTheme(event.matches ? "dark" : "light");
    };
    system.addEventListener("change", follow);
    return () => system.removeEventListener("change", follow);
  }, []);

  // Saved only when the visitor clicks, so a later change of the system setting is still followed until then.
  function toggleTheme() {
    const next = theme === "dark" ? "light" : "dark";
    chosen.current = true;
    setTheme(next);
    try {
      localStorage.setItem("theme", next);
    } catch {
      // Storage is blocked (private mode, sandboxed frame): the choice lasts until the page is closed.
    }
  }

  const page = PAGES.find((p) => p.id === pageId) ?? PAGES[0]!;

  return (
    <>
      <header className="topbar">
        <span className="brand">
          Curve engine <span aria-hidden="true">📈</span>
        </span>
        <nav aria-label="Pages">
          {PAGES.map((p) => (
            <button
              key={p.id}
              type="button"
              className="tab"
              aria-current={p.id === page.id ? "page" : undefined}
              onClick={() => setPageId(p.id)}
            >
              {p.label}
            </button>
          ))}
        </nav>
        <div className="actions">
          <button
            type="button"
            className="icon-button"
            aria-label={theme === "dark" ? "Switch to light mode" : "Switch to dark mode"}
            title={theme === "dark" ? "Switch to light mode" : "Switch to dark mode"}
            onClick={toggleTheme}
          >
            {theme === "dark" ? <SunIcon /> : <MoonIcon />}
          </button>
          <a
            className="icon-button"
            href={REPO_URL}
            target="_blank"
            rel="noreferrer"
            aria-label="GitHub repository"
            title="GitHub"
          >
            <GitHubIcon />
          </a>
        </div>
      </header>
      <main>{page.render()}</main>
    </>
  );
}

const iconProps = {
  width: 20,
  height: 20,
  viewBox: "0 0 16 16",
  fill: "currentColor",
  "aria-hidden": true,
} as const;

function GitHubIcon() {
  return (
    <svg {...iconProps}>
      <path d="M8 0C3.58 0 0 3.58 0 8c0 3.54 2.29 6.53 5.47 7.59.4.07.55-.17.55-.38 0-.19-.01-.82-.01-1.49-2.01.37-2.53-.49-2.69-.94-.09-.23-.48-.94-.82-1.13-.28-.15-.68-.52-.01-.53.63-.01 1.08.58 1.23.82.72 1.21 1.87.87 2.33.66.07-.52.28-.87.51-1.07-1.78-.2-3.64-.89-3.64-3.95 0-.87.31-1.59.82-2.15-.08-.2-.36-1.02.08-2.12 0 0 .67-.21 2.2.82.64-.18 1.32-.27 2-.27.68 0 1.36.09 2 .27 1.53-1.04 2.2-.82 2.2-.82.44 1.1.16 1.92.08 2.12.51.56.82 1.27.82 2.15 0 3.07-1.87 3.75-3.65 3.95.29.25.54.73.54 1.48 0 1.07-.01 1.93-.01 2.2 0 .21.15.46.55.38A8.013 8.013 0 0016 8c0-4.42-3.58-8-8-8z" />
    </svg>
  );
}

function MoonIcon() {
  return (
    <svg {...iconProps}>
      <path d="M6 .278a.77.77 0 0 1 .08.858 7.2 7.2 0 0 0-.878 3.46c0 4.021 3.278 7.277 7.318 7.277q.792-.001 1.533-.16a.79.79 0 0 1 .81.316.73.73 0 0 1-.031.893A8.35 8.35 0 0 1 8.344 16C3.734 16 0 12.286 0 7.71 0 4.266 2.114 1.312 5.124.06A.75.75 0 0 1 6 .278" />
    </svg>
  );
}

function SunIcon() {
  return (
    <svg {...iconProps}>
      <path d="M8 12a4 4 0 1 0 0-8 4 4 0 0 0 0 8M8 0a.5.5 0 0 1 .5.5v2a.5.5 0 0 1-1 0v-2A.5.5 0 0 1 8 0m0 13a.5.5 0 0 1 .5.5v2a.5.5 0 0 1-1 0v-2A.5.5 0 0 1 8 13m8-5a.5.5 0 0 1-.5.5h-2a.5.5 0 0 1 0-1h2a.5.5 0 0 1 .5.5M3 8a.5.5 0 0 1-.5.5h-2a.5.5 0 0 1 0-1h2A.5.5 0 0 1 3 8m10.657-5.657a.5.5 0 0 1 0 .707l-1.414 1.415a.5.5 0 1 1-.707-.708l1.414-1.414a.5.5 0 0 1 .707 0m-9.193 9.193a.5.5 0 0 1 0 .707L3.05 13.657a.5.5 0 0 1-.707-.707l1.414-1.414a.5.5 0 0 1 .707 0m9.193 2.121a.5.5 0 0 1-.707 0l-1.414-1.414a.5.5 0 0 1 .707-.707l1.414 1.414a.5.5 0 0 1 0 .707M4.464 4.465a.5.5 0 0 1-.707 0L2.343 3.05a.5.5 0 1 1 .707-.707l1.414 1.414a.5.5 0 0 1 0 .708" />
    </svg>
  );
}
