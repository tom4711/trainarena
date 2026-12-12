# Mehrfachauswahl (PR 1 von 3) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Fragetyp „Mehrfachauswahl“ (mehrere richtige Optionen, alles oder nichts) end-to-end, plus das gemeinsame Antwortmodell, auf dem Sortieren und Schätzen aufbauen.

**Architecture:** Spielerantworten werden ein `PlayerAnswer` statt `int`; `AnswerGrading` entscheidet Gültigkeit und Richtigkeit je `QuestionKind`. Runde, Rennen, Auswertung und 50/50 fragen nur noch `AnswerGrading`. Neuer Hub-Aufruf `SubmitChoices(int[])`, Nachrichten tragen `kind` und `correctIndexes`.

**Tech Stack:** .NET 11, ASP.NET Core SignalR, EF Core (SQLite, Migrations), Razor Pages, Vanilla JS, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-12-neue-fragetypen-design.md`

## Global Constraints
- Wertung alles oder nichts; Zeitbonus und IHK-Punkte unverändert über `countsAsCorrect`.
- 2–6 Optionen, mindestens eine richtig; bei Mehrfachauswahl ist auch „alle richtig“ erlaubt.
- Bestehende Quizze, CSV/JSON-Dateien und `SubmitAnswer(int)` funktionieren unverändert.
- UI-Farben nur über Tokens in `wwwroot/css/theme.css`; Antworten immer mit Farbe UND Form.
- UI-Texte deutsch; Domäne gibt `GameError`-Codes, Texte in `GameErrorMessages`.

## Review Focus
- Doppelte oder unsortierte Indizes (`[2,0,2]`) → als Menge `{0,2}` werten, nicht ablehnen. Test in Task 1.
- Leere Auswahl `[]` → `GameError.InvalidOption`, Antwort zählt nicht als abgegeben. Test in Task 1.
- `SubmitAnswer(int)` auf eine Mehrfachauswahl-Frage (alter Client) → wie Auswahl `[i]` werten. Test in Task 2.
- 50/50 bei Mehrfachauswahl mit weniger als zwei falschen Optionen → `FiftyFiftyNeedsOptions`. Test in Task 2.
- Bestehende Fragen nach Migration: `CorrectIndexes` null → Einzelwahl mit `CorrectIndex`. Test in Task 3.

---

### Task 1: Antwortmodell und Bewertung

**Files:**
- Create: `src/TrainArena/Game/PlayerAnswer.cs`, `src/TrainArena/Game/AnswerGrading.cs`
- Modify: `src/TrainArena/Game/QuizQuestion.cs`
- Test: `tests/TrainArena.Tests/AnswerGradingTests.cs`

**Interfaces:**
- Produces: `enum QuestionKind { Single, MultiSelect }` (Ordering/Estimate folgen in PR 2/3);
  `QuizQuestion.Kind` (Default `Single`), `QuizQuestion.CorrectIndexes : IReadOnlyList<int>` (Default: `[CorrectIndex]`);
  `sealed record PlayerAnswer(IReadOnlyList<int> Indexes)` mit `static PlayerAnswer Choice(int index)`;
  `static class AnswerGrading { (GameError? Error, bool Correct) Grade(QuizQuestion q, PlayerAnswer a) }`.

- [ ] Tests: `Single_correct_index_is_correct`, `Single_more_than_one_index_is_invalid`, `Multi_exact_set_is_correct` (Optionen 4, richtig `[0,2]`, Antwort `[2,0]` → correct), `Multi_subset_is_wrong` (`[0]` → false), `Multi_superset_is_wrong` (`[0,1,2]` → false), `Multi_duplicates_are_a_set` (`[2,0,2]` → correct), `Empty_answer_is_invalid`, `Out_of_range_index_is_invalid`.
- [ ] Laufen lassen → FAIL (Typen fehlen).
- [ ] Implementieren; Ungültig = `GameError.InvalidOption`.
- [ ] Laufen lassen → PASS. Commit.

### Task 2: Spielablauf (Runde, Rennen, Auswertung, 50/50, Hub)

**Files:**
- Modify: `Game/SyncRound.cs` (speichert `PlayerAnswer`), `Game/GameSession.cs` (`SubmitAnswer(string, PlayerAnswer, DateTimeOffset)`, `SubmitRaceAnswer(string, PlayerAnswer, …)`; int-Überladungen delegieren; `StartQuestion` prüft `CorrectIndexes` statt `CorrectIndex`), `Game/ReviewStatistics.cs` (Counts je gewählter Option, `CorrectCount` über `AnswerGrading`), `Game/QuestionReviewStat.cs` + `QuestionClosed` + `RaceSubmitResult` (+`CorrectIndexes`, +`Kind`), `Game/PowerUps/PowerUpEngine.cs` (50/50 maskiert nur Optionen außerhalb `CorrectIndexes`, 2 Stück bei ≥ 4 Optionen sonst 1; braucht ≥ 1 falsche bei Single, ≥ 2 bei Multi), `Contracts/HubMessages.cs` (`QuestionStartedMessage.Kind`, `QuestionEndedMessage.CorrectIndexes`, `QuestionReviewDto.CorrectIndexes`, `Kind`), `Application/GameCoordinator.cs` (`SubmitChoicesAsync`), `Hubs/GameHub.cs` (`SubmitChoices(int[] optionIndexes, int? questionIndex)`).
- Test: `tests/TrainArena.Tests/MultiSelectGameTests.cs`

**Interfaces:**
- Consumes: Task 1.
- Produces: Hub `SubmitChoices(int[] optionIndexes, int? questionIndex)`; DTO-Feld `kind` = `"single"` | `"multi"`; `correctIndexes: int[]` in QuestionEnded und Review.

- [ ] Tests: `Multi_round_scores_only_exact_set`, `Multi_race_answer_advances_and_scores`, `Legacy_int_submit_on_multi_is_single_choice`, `Review_counts_each_selected_option`, `FiftyFifty_never_masks_a_correct_option_in_multi`, `FiftyFifty_multi_needs_two_wrong_options`, `Exam_mode_multi_awards_ihk_points_only_when_exact`, Hub-Test `SubmitChoices_over_signalr_is_accepted`.
- [ ] FAIL → implementieren → PASS (gesamte Suite, weil Signaturen sich ändern). Commit.

### Task 3: Persistenz, Editor und Import

**Files:**
- Modify: `Data/Entities/QuestionDisplayKind.cs` (`MultiSelect = 2`), `Data/Entities/Question.cs` (`string? CorrectIndexes`, kommagetrennt), neue Migration `AddMultiSelect`, `Data/QuizRules.cs` (`ValidateQuestion` mit `IReadOnlyList<int> correctIndexes` für Multi; `ParseIndexes/FormatIndexes`), `Game/QuizQuestionMapper.cs`, `Application/QuizEditorService.cs` + `Pages/Editor/Edit.cshtml(.cs)` (Fragetyp „Mehrfachauswahl“, Checkbox je Option `correctIndexes`, Karten-Badge), `Data/QuizJsonImport.cs` (`displayKind: "multi"|"multiselect"|"mehrfachauswahl"`, `correctIndexes: [..]`), `Data/QuizImport.cs` (optionale Spalte `Typ`/`Type`; bei `multi` alle Tokens der Richtig-Spalte), `docs/quizzes/` Beispiel + README-Abschnitt.
- Test: `QuizRulesTests`, `QuizJsonImportTests`, `QuizImportTests`, `QuizPersistenceTests` (Ergänzungen).

- [ ] Tests: `Multi_requires_at_least_one_correct`, `Json_multi_import_reads_correctIndexes`, `Csv_type_multi_reads_all_tokens`, `Csv_without_type_column_keeps_first_token` (Kahoot unverändert), `Legacy_question_maps_to_single`, `Editor_saves_multi_question`.
- [ ] FAIL → implementieren → PASS. Migration per `dotnet ef migrations add AddMultiSelect`. Commit.

### Task 4: Spieler- und Host-Ansicht

**Files:**
- Modify: `wwwroot/player/question.js` (bei `kind === "multi"`: Kacheln umschalten `is-selected` + `aria-pressed`, Button „Abgeben“ ab 1 Auswahl, Hinweis „Mehrere Antworten möglich“), `wwwroot/js/hub-client.js` (`submitChoices`), `wwwroot/player/index.html`, `player.css`, `wwwroot/js/host/question.js` (Hinweis + Reveal markiert alle `correctIndexes`), `wwwroot/js/host/results.js` (mehrere `is-correct`).
- Test: `tests/javascript/hub-client.test.cjs`, `PlayerUiSmokeTests` (Abgeben-Button vorhanden).

- [ ] Tests ergänzen → FAIL → implementieren → PASS.
- [ ] App im Docker starten, Mehrfachauswahl-Frage im Browser (Playwright) als Host und Spieler durchspielen, Screenshots hell/dunkel.
- [ ] Commit, Push, Draft-PR.
