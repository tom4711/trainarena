/*
 * Light/dark theme switch (Host, Editor, Player).
 * Load synchronously in <head> so the stored choice applies before first paint.
 * - No stored choice → follow the OS (prefers-color-scheme), nothing is written.
 * - Toggle → store "light" or "dark" and set <html data-theme>.
 */
(() => {
  const STORAGE_KEY = "trainarena.theme";
  const root = document.documentElement;

  function readStored() {
    try {
      const v = localStorage.getItem(STORAGE_KEY);
      return v === "light" || v === "dark" ? v : null;
    } catch {
      return null;
    }
  }

  function systemTheme() {
    try {
      return window.matchMedia && window.matchMedia("(prefers-color-scheme: light)").matches
        ? "light"
        : "dark";
    } catch {
      return "dark";
    }
  }

  function current() {
    return readStored() || systemTheme();
  }

  function apply(theme) {
    if (theme === "light" || theme === "dark") {
      root.setAttribute("data-theme", theme);
    } else {
      root.removeAttribute("data-theme");
    }
    syncControls();
  }

  function set(theme) {
    if (theme !== "light" && theme !== "dark") return;
    try {
      localStorage.setItem(STORAGE_KEY, theme);
    } catch {
      /* private mode: still switch for this page */
    }
    apply(theme);
  }

  function toggle() {
    const next = current() === "light" ? "dark" : "light";
    set(next);
    return next;
  }

  function syncControls() {
    const theme = current();
    const label = theme === "light" ? "Dunkles Design einschalten" : "Helles Design einschalten";
    const meta = document.querySelector('meta[name="theme-color"]');
    if (meta) meta.setAttribute("content", theme === "light" ? "#f5f6fa" : "#070b1a");
    if (!document.querySelectorAll) return;
    document.querySelectorAll("[data-theme-toggle]").forEach((btn) => {
      btn.setAttribute("aria-label", label);
      btn.setAttribute("title", label);
      btn.setAttribute("aria-pressed", theme === "light" ? "true" : "false");
    });
  }

  function wire() {
    document.querySelectorAll("[data-theme-toggle]").forEach((btn) => {
      if (btn.dataset.themeWired) return;
      btn.dataset.themeWired = "1";
      btn.addEventListener("click", toggle);
    });
    syncControls();
  }

  apply(readStored());

  try {
    const mq = window.matchMedia && window.matchMedia("(prefers-color-scheme: light)");
    if (mq && mq.addEventListener) mq.addEventListener("change", syncControls);
  } catch {
    /* ignore */
  }

  if (document.readyState === "loading") {
    document.addEventListener("DOMContentLoaded", wire);
  } else {
    wire();
  }

  window.TrainArenaTheme = { STORAGE_KEY, current, set, toggle, systemTheme };
})();
