(() => {
  const fmt = window.TrainArenaQuestionFormat;
  if (!fmt?.renderQuestionText) {
    return;
  }

  function bindPreview(form) {
    const preview = form.querySelector(".js-question-preview");
    const answers = form.querySelector(".js-preview-answers");
    const time = form.querySelector(".js-preview-time");
    const image = form.querySelector(".js-preview-image");
    const field = (name) => form.elements.namedItem(name);
    let imageUrl;

    function updateImage() {
      if (imageUrl) URL.revokeObjectURL(imageUrl);
      const file = field("image").files[0];
      imageUrl = file ? URL.createObjectURL(file) : null;
      const original = field("removeImage")?.checked ? null : form.querySelector(".q-thumb")?.src;
      image.hidden = !(imageUrl || original);
      if (image.hidden) image.removeAttribute("src");
      else image.src = imageUrl || original;
    }

    function updateAnswers() {
      const kind = field("displayKind").value;
      answers.replaceChildren();
      if (["Text", "WordCloud", "Estimate"].includes(kind)) {
        const input = document.createElement("div");
        input.className = "preview-input";
        input.textContent = kind === "Text" ? "Deine Antwort (Ausgabe)"
          : kind === "WordCloud" ? "Ein Wort oder Begriff" : "Deine Schätzung";
        if (kind === "Estimate") {
          const unit = document.createElement("span");
          unit.textContent = field("estimateUnit").value.trim();
          input.appendChild(unit);
        }
        answers.appendChild(input);
      } else {
        const options = kind === "TrueFalse" ? ["Wahr", "Falsch"]
          : Array.from(form.querySelectorAll(".mc-option"), (el) => el.value.trim()).filter(Boolean);
        const minimum = kind === "Ordering" ? 3 : 2;
        while (options.length < minimum) options.push("Option " + "ABCDEF"[options.length]);
        // Show an example permutation, without marking any correct answer.
        if (kind === "Ordering") options.push(options.shift());
        options.forEach((text, index) => {
          const tile = document.createElement("div");
          tile.className = "ans-tile";
          tile.dataset.slot = index;
          const badge = document.createElement("span");
          badge.className = "ans-badge";
          badge.innerHTML = window.TrainArenaShared.answerShape(index).svg;
          tile.append(badge, text);
          answers.appendChild(tile);
        });
      }
      if (!["TrueFalse", "Poll", "Mc"].includes(kind)) {
        const submit = document.createElement("div");
        submit.className = "preview-submit";
        submit.textContent = "Abgeben";
        answers.appendChild(submit);
      }
    }

    function update() {
      fmt.renderQuestionText(preview, field("text").value || "Deine Frage");
      time.textContent = (field("timeLimitSeconds").value || "–") + " s";
      updateAnswers();
    }

    form.addEventListener("input", update);
    field("displayKind").addEventListener("change", updateAnswers);
    field("image").addEventListener("change", updateImage);
    field("removeImage")?.addEventListener("change", updateImage);
    update();
    updateImage();
  }

  function renderStaticPreviews() {
    document.querySelectorAll("[data-q-preview-for]").forEach((target) => {
      const id = target.getAttribute("data-q-preview-for");
      const src = id ? document.getElementById(id) : null;
      if (!src) {
        return;
      }
      const text = src instanceof HTMLTextAreaElement ? src.value : src.textContent;
      fmt.renderQuestionText(target, text ?? "");
    });
  }

  document.querySelectorAll("[data-question-form]").forEach(bindPreview);
  renderStaticPreviews();
})();
