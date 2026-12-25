# Architektur

Kurzer Überblick für alle, die am Code arbeiten. TrainArena ist **ein** ASP.NET-Core-Prozess: Räume leben im Arbeitsspeicher, Quizze in SQLite. Ein Neustart beendet laufende Spiele, die Quizze bleiben.

```mermaid
flowchart LR
    Host["Host-Seite<br/>wwwroot/js/host"] <-->|SignalR| Hub
    Player["Spieler-Seite<br/>wwwroot/player"] <-->|SignalR| Hub
    Editor["Editor<br/>Pages/Editor"] --> Service[QuizEditorService]
    Hub[GameHub] --> Coordinator[GameCoordinator]
    Coordinator --> Session["GameSession<br/>ein Raum"]
    Coordinator --> Scheduler[RoomScheduler]
    Service --> DB[(SQLite)]
    Coordinator -->|beim Erstellen des Raums| DB
```

## Schichten

Alles liegt in einem Projekt. Welcher Ordner welchen kennen darf, prüft `ArchitectureTests`.

| Ordner in `src/TrainArena` | Aufgabe | Kennt |
|----------------------------|---------|-------|
| `Game` | Spielregeln: Raum, Wertung, Power-Ups, Timer. Ohne Datenbank, SignalR oder Texte für die Oberfläche | – |
| `Contracts` | Nachrichten zwischen Server und Browser (`HubMessages`, `IGameClient`) | – |
| `Data` | Datenbank, Entities, Fragetypen (`QuestionTypes`) und Regeln für Fragen (`QuizRules`, `QuestionDraft`) | – |
| `Images` | Fragebilder speichern und erkennen | – |
| `Import` | CSV und JSON lesen, JSON schreiben | `Data`, `Images` |
| `Application` | Abläufe: Raum erstellen, Runde, Rennen, Reconnect, Editor | alle darüber |
| `Hubs`, `Pages`, `Hosting` | SignalR, Razor Pages, Start, Einstellungen, Zugriffsschutz | alle |

`Data` benutzt aus `Game` nur die Konstante für die Länge getippter Antworten.

## Ablauf einer Runde

1. `GameHub` nimmt den Aufruf an und gibt ihn an `GameCoordinator` weiter. Der prüft, ob der Aufrufer das darf.
2. `RoundFlow` startet die Frage: `GameSession.StartQuestion` ändert den Zustand, `RoomScheduler` stellt den Timer, `RoomNotifier` schickt `QuestionStarted`.
3. Antworten gehen an `GameSession.SubmitAnswer`. Haben alle geantwortet oder läuft der Timer ab, schließt die Session die Frage. Das gelingt nur einmal, auch wenn beides gleichzeitig passiert.
4. `RoundFlow.PublishQuestionClosedAsync` schickt Auflösung und Rangliste. Erst die Rangliste sagt jedem Spieler, ob seine Antwort richtig war; `AnswerAccepted` bestätigt nur den Eingang. Die Seiten zeigen die Rangliste zwei Sekunden nach der Lösung (`createRevealBeat` in `shared.js`, `RoundFlow.RevealBeat`). Danach geht es mit „Weiter“ oder Auto-Weiter zur nächsten Frage.
5. `GameFinisher` schickt das Endergebnis und lässt den Raum noch eine Weile bestehen, damit Neuladen funktioniert.

Beim Async-Rennen übernimmt `RaceFlow` die Schritte 2 bis 4 für jeden Spieler einzeln. Nach einem Neuladen schickt `ReconnectSync` den aktuellen Stand.

Regeln in `Game` liefern `Result` oder `Result<T>`: entweder ein Wert oder ein `GameError`. Die deutschen Texte dazu stehen in `GameErrorMessages`.

## Sperren

- Jede `GameSession` hat **eine** Sperre. Jede Änderung passiert darunter, nach außen gehen nur unveränderliche Kopien.
- Unter der Sperre wird nie gewartet: kein `await`, keine Datenbank, keine Nachrichten. Erst den Zustand ändern, dann senden.
- `GameSessionStore` ist ein `ConcurrentDictionary` der Räume. Räume beeinflussen sich nicht.

## Timer

`RoomScheduler` hat je Raum höchstens einen Timer pro Zweck. Ein neuer ersetzt den alten.

| Zweck | Dauer |
|-------|-------|
| Ende der Frage oder nächster Ablauf im Rennen | Zeitlimit der Frage |
| Auto-Weiter | 3, 5 oder 10 Sekunden |
| Wartezeit, wenn ein Spieler die Verbindung verliert | 3 Sekunden |
| Beendeten Raum entfernen | `RoomRetentionMinutes`, Standard 30 Minuten |

Ein Timer kann ausgelöst werden, während sich der Raum gerade ändert. Deshalb prüft jede Aktion den Zustand noch einmal unter der Sperre. Räume, in denen niemand mehr verbunden ist, entfernt `AbandonedRoomCleanupService`; er schaut jede Minute nach.

Zeit kommt immer aus `TimeProvider`, damit Tests sie vorstellen können.

## Neuer Fragetyp

1. Wert in `QuestionDisplayKind` und Beschreibung in `QuestionTypes` ergänzen. Editor-Liste, Import, Export und Prüfung lesen daraus.
2. Spielt sich der Typ anders als die vorhandenen: Wert in `QuestionKind`, Regeln in `QuestionKindTraits`, Wertung in `AnswerGrading`, Name in `Contracts.QuestionKinds` und die Zuordnung in `QuizQuestionMapper` und `GameMessageMapper`.
3. Eigene Felder im Formular: `Pages/Editor/_QuestionForm.cshtml` und `wwwroot/js/editor.js`.
4. Darstellung im Spiel: `wwwroot/js/host/question.js` und `wwwroot/player/question.js`.

`QuestionTypesTests` läuft über alle Werte und meldet fehlende Beschreibungen.

## Browser-Code

Klassische Skripte ohne Build-Schritt. `js/hub-client.js` kennt die Namen aller Hub-Ereignisse, ein Test vergleicht sie mit `IGameClient`. Alles wird lokal ausgeliefert, weil im Schulungsraum oft kein Internet da ist.

## Tests

| Ort | Prüft |
|-----|-------|
| `tests/TrainArena.Tests` | Regeln, Abläufe über SignalR und Seiten mit einer Server-Instanz im Test |
| `tests/javascript` | einzelne Skripte mit `node --test` |
| `tests/e2e` | ganze Runden und das Frageformular im echten Browser |
