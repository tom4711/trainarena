(() => {
  const MIN_FIT = 0.45;
  /** Below this factor a long word or code line may break; shrinking further would hurt more. */
  const MIN_FIT_FOR_WIDTH = 0.7;
  const FIT_STEP = 0.05;

  /**
   * Beamer stage: the running question fills the window, with the leaderboard beside the solution.
   * The sizes live in host.css; this view lowers their factor --fit until everything is readable
   * without scrolling. Below the smallest factor the page scrolls.
   */
  function createStage({ $ }) {
    const live = $("live");
    const questionText = $("question-text");
    const questionImage = $("question-image");
    const options = $("options");
    const btnNext = $("btn-next");

    function isTooTall() {
      // A long leaderboard may leave the window; the solution and „Weiter“ may not.
      const bottom = live.classList.contains("is-ranking")
        ? btnNext.getBoundingClientRect().bottom + window.scrollY
        : document.documentElement.scrollHeight;
      return bottom > window.innerHeight;
    }

    function isTooWide() {
      const boxes = [...questionText.querySelectorAll("pre"), ...options.querySelectorAll(".opt-text")];
      return boxes.some((el) => el.scrollWidth > el.clientWidth + 1);
    }

    function fit() {
      if (!live.classList.contains("is-stage")) return;
      let factor = 1;
      live.style.setProperty("--fit", "1");
      const shrinkWhile = (overflows, min) => {
        while (factor > min && overflows()) {
          factor = Math.max(min, factor - FIT_STEP);
          live.style.setProperty("--fit", factor.toFixed(2));
        }
      };
      live.classList.add("is-measuring");
      shrinkWhile(isTooWide, MIN_FIT_FOR_WIDTH);
      live.classList.remove("is-measuring");
      shrinkWhile(isTooTall, MIN_FIT);
    }

    function showQuestion() {
      live.classList.add("is-stage");
      live.classList.remove("is-ranking");
      const hasImage = !questionImage.classList.contains("hidden");
      live.classList.toggle("is-side", hasImage || questionText.querySelector("pre") !== null);
      window.scrollTo(0, 0);
      fit();
    }

    /** After the last question the ranking stays secret, so the solution keeps the whole stage. */
    function showLeaderboard(withRanking) {
      live.classList.add("is-stage");
      live.classList.toggle("is-ranking", Boolean(withRanking));
    }

    /** Race and final screen are lists: they scroll at normal size. */
    function leave() {
      live.classList.remove("is-stage", "is-ranking", "is-side");
      live.style.removeProperty("--fit");
    }

    function bind() {
      window.addEventListener("resize", fit);
      questionImage.addEventListener("load", fit);
      document.fonts?.ready.then(fit);
    }

    return { bind, fit, showQuestion, showLeaderboard, leave };
  }

  window.TrainArenaHost = Object.assign(window.TrainArenaHost || {}, { createStage });
})();
