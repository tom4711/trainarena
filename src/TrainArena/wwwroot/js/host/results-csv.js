(() => {
  /**
   * Results export for the host: one row per player with score, optional IHK grade and
   * right/wrong per question, then a legend with the question texts. Semicolon-separated with a
   * BOM so German Excel opens it directly.
   */
  const SEP = ";";

  function cell(value) {
    let text = value === null || value === undefined ? "" : String(value);
    // Formula injection: nicknames are typed by players.
    if (/^[=+\-@\t\r]/.test(text)) text = "'" + text;
    if (/[";\n\r]/.test(text)) text = `"${text.replace(/"/g, '""')}"`;
    return text;
  }

  function row(values) {
    return values.map(cell).join(SEP);
  }

  function plainText(text) {
    return String(text || "").replace(/```[\s\S]*?```/g, "[Code]").replace(/\s+/g, " ").trim();
  }

  /** finished: GameFinished message; hostResults: HostResults message. Returns the CSV text. */
  function buildResultsCsv(finished, hostResults) {
    const review = finished?.review || [];
    const players = hostResults?.players || [];
    const ihk = new Map((finished?.examMode ? finished.ihkResults || [] : []).map((r) => [r.nickname, r]));
    const header = ["Rang", "Nickname", "Punkte"];
    if (ihk.size) header.push("IHK-Punkte", "Note", "Bestanden");
    header.push("Richtig", "Beantwortet");
    review.forEach((r) => header.push(`F${r.index + 1}`));

    const lines = [row(header)];
    players.forEach((p, i) => {
      const answers = p.answers || [];
      const values = [i + 1, p.nickname, p.score];
      if (ihk.size) {
        const r = ihk.get(p.nickname);
        values.push(r ? r.points : "", r ? r.grade : "", r ? (r.passed ? "ja" : "nein") : "");
      }
      values.push(answers.filter((a) => a === true).length, answers.filter((a) => a !== null).length);
      answers.forEach((a) => values.push(a === true ? "richtig" : a === false ? "falsch" : "–"));
      lines.push(row(values));
    });

    lines.push("");
    lines.push(row(["Frage", "Text", "Anteil richtig"]));
    review.forEach((r) => {
      const pct = r.answeredCount > 0 ? `${Math.round((100 * r.correctCount) / r.answeredCount)} %` : "–";
      lines.push(row([`F${r.index + 1}`, plainText(r.text), pct]));
    });
    return "\uFEFF" + lines.join("\r\n") + "\r\n";
  }

  function fileName(date = new Date()) {
    const pad = (n) => String(n).padStart(2, "0");
    return `trainarena-ergebnisse-${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}-${pad(date.getHours())}${pad(date.getMinutes())}.csv`;
  }

  function download(csv, name) {
    const blob = new Blob([csv], { type: "text/csv;charset=utf-8" });
    const url = URL.createObjectURL(blob);
    const a = document.createElement("a");
    a.href = url;
    a.download = name;
    document.body.appendChild(a);
    a.click();
    a.remove();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
  }

  window.TrainArenaHost = Object.assign(window.TrainArenaHost || {}, {
    resultsCsv: { buildResultsCsv, fileName, download },
  });
})();
