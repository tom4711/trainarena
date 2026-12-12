# Sortieren (PR 2 von 3) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans. Steps use checkbox (`- [ ]`) syntax.

**Goal:** Fragetyp „Sortieren“: 3–6 Begriffe, pro Raum gemischt, Spieler tippen die Reihenfolge, richtig nur bei kompletter Reihenfolge.

**Architecture:** Baut auf `PlayerAnswer`/`AnswerGrading` aus PR 88 auf. Begriffe werden in richtiger Reihenfolge gespeichert (keine Migration). `GameSession.SetQuestions` mischt jede Sortierfrage einmal pro Raum (`_random`) und setzt `CorrectIndexes` auf die angezeigten Positionen in richtiger Reihenfolge. Spieler senden über `SubmitChoices` die Indizes in getippter Reihenfolge.

**Spec:** `docs/superpowers/specs/2026-12-12-neue-fragetypen-design.md`

## Global Constraints
- 3–6 Begriffe; alles oder nichts; kein 50/50 (`GameError.FiftyFiftyNotForKind`).
- Wire-Name `order`; DB `QuestionDisplayKind.Ordering = 3`.
- Farbe UND Form; Farben nur über Tokens.

## Review Focus
- Mischung darf nie die richtige Reihenfolge ergeben (sonst gratis). Test Task 1.
- Antwort mit fehlender/doppelter Position → `InvalidOption`. Test Task 1.
- Rennen: alle Spieler sehen dieselbe gemischte Reihenfolge der Frage. Test Task 1.
- Review: `Counts[i]` = wie oft Begriff i an richtiger Stelle lag. Test Task 1.
- CSV mit `Typ=order` und leerer Richtig-Spalte wird importiert. Test Task 2.

### Task 1: Domäne
Files: `Game/QuizQuestion.cs` (`QuestionKind.Ordering`), `Game/AnswerGrading.cs`, `Game/GameSession.cs` (`SetQuestions` mischt), `Game/ReviewStatistics.cs`, `Game/PowerUps/PowerUpEngine.cs`, `Game/GameError.cs` + `Application/GameErrorMessages.cs`, `Contracts/HubMessages.cs` (`QuestionKinds.Ordering = "order"`). Test: `tests/TrainArena.Tests/OrderingGameTests.cs`.
- [ ] Tests: `Ordering_exact_sequence_is_correct`, `Ordering_wrong_sequence_is_wrong`, `Ordering_incomplete_or_duplicate_is_invalid`, `SetQuestions_shuffles_ordering_never_identity`, `Ordering_round_scores_and_reveals_sequence`, `Ordering_review_counts_correct_positions`, `FiftyFifty_not_for_ordering`.
- [ ] RED → implementieren → GREEN, Commit.

### Task 2: Editor, Import, Mapper
Files: `Data/Entities/QuestionDisplayKind.cs`, `Data/QuizRules.cs` („Sortieren braucht 3 bis 6 Begriffe.“), `Game/QuizQuestionMapper.cs`, `Data/QuizJsonImport.cs` (`order|ordering|sortieren|reihenfolge`), `Data/QuizImport.cs` (Richtig-Spalte bei `order` ignorieren), `Application/QuizEditorService.cs`, `Pages/Editor/Edit.cshtml`, READMEs. Test: `tests/TrainArena.Tests/OrderingPersistenceTests.cs` inkl. SignalR-Durchlauf.
- [ ] RED → implementieren → GREEN, Commit.

### Task 3: UI
Files: `player/question.js`, `player.css`, `js/shared.js` (`kindLabel`), `js/host/question.js` (Reveal: richtige Reihenfolge), `js/host/results.js`, `player/powerups.js` (50/50 aus bei `order`). E2E per Playwright hell/dunkel, Screenshots. Commit, Push, Draft-PR.
