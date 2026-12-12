# Neue Fragetypen: Mehrfachauswahl, Sortieren, Schätzen

Status: von Thomas freigegeben (12.12.2026, „passt so“).

## Warum
TrainArena kennt nur Multiple Choice und Wahr/Falsch mit genau einer richtigen Antwort. Für die
Azubi-Vorbereitung fehlen Fragen, wie sie in der IHK-Prüfung vorkommen (mehrere richtige Antworten,
Reihenfolgen, Zahlenwerte).

## Ziele
- Drei neue Typen, in dieser Reihenfolge und je ein eigener PR: Mehrfachauswahl, Sortieren, Schätzen.
- Wertung immer alles oder nichts (wie IHK), Zeitbonus wie bisher.
- Jeder Typ funktioniert in Editor, CSV/JSON-Import, klassischem Modus, Async-Rennen, Prüfungsmodus
  und der Fragen-Auswertung am Ende.

## Nicht-Ziele
- Teilpunkte. Code-Output raten (Freitext) und Umfrage/Wortwolke kommen später.
- Drag & Drop beim Sortieren (Tippen in Reihenfolge ist auf Handys zuverlässiger).

## Regeln pro Typ
- **Mehrfachauswahl:** 2–6 Optionen, mindestens eine richtig. Spieler tippen Optionen an
  (umschalten) und drücken „Abgeben“. Richtig nur bei exakt der richtigen Menge. 50/50 streicht zwei
  falsche Optionen (braucht mindestens zwei falsche).
- **Sortieren:** 3–6 Begriffe, im Editor in richtiger Reihenfolge eingetragen; pro Raum gemischt
  angezeigt. Spieler tippen sie der Reihe nach an (Nummer erscheint, erneutes Tippen nimmt zurück),
  dann „Abgeben“. Richtig nur bei komplett richtiger Reihenfolge. Kein 50/50.
- **Schätzen:** Zielwert und Toleranz (optional Einheit). Spieler tippen eine Zahl ein. Richtig, wenn
  |Antwort − Ziel| ≤ Toleranz. Auflösung zeigt Zielwert und wer am nächsten dran war. Kein 50/50.

## Ansätze
1. **Gemeinsames Antwortmodell (gewählt):** Eine Spielerantwort ist ein `PlayerAnswer`
   (Liste von Optionsindizes oder eine Zahl); eine zentrale Bewertung (`AnswerGrading`) prüft
   Gültigkeit und Richtigkeit je Fragetyp. Runde, Rennen, Auswertung und Power-ups nutzen nur diese
   Stelle. Mehrfachauswahl legt das Fundament, Sortieren und Schätzen fügen je einen Fall hinzu.
2. Pro Typ eigene Hub-Methoden und Pfade durch GameSession: schneller für Typ 1, aber dreifache
   Logik in Runde, Rennen und Auswertung.
3. Antworten als frei formatierter String: flexibel, aber ohne Typprüfung und fehleranfällig.

## Umsetzung (Leitplanken)
- Domäne: `QuestionKind` und Lösungsdaten (`CorrectIndexes`, `EstimateTarget/Tolerance`) an
  `QuizQuestion`; `SyncRound`/`ReviewStatistics` speichern `PlayerAnswer` statt `int`.
- Hub: bestehendes `SubmitAnswer(int)` bleibt; neu `SubmitChoices(int[])` (Mehrfachauswahl,
  Sortieren) und `SubmitEstimate(double)`. Nachrichten bekommen `kind` und die Lösung.
- Persistenz: neue `QuestionDisplayKind`-Werte, neue Spalten per EF-Migration je PR.
- Import: JSON `displayKind` + `correctIndexes` / `target` / `tolerance`; CSV optional Spalte `Typ`.
- UI: Farben nur über Tokens in `wwwroot/css/theme.css`; Antworten immer mit Farbe und Form.
