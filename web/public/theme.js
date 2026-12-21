// Set the theme before the first paint, so a dark page does not flash white.
// This is a separate file, not an inline script, because the Content-Security-Policy allows only same-origin scripts.
(function () {
  var saved = null;
  try {
    saved = localStorage.getItem("theme");
  } catch {
    // Storage is blocked: fall back to the system setting.
  }
  var dark =
    saved === "dark" || (saved !== "light" && window.matchMedia("(prefers-color-scheme: dark)").matches);
  document.documentElement.dataset.theme = dark ? "dark" : "light";
})();
