# TrainArena

[![CI](https://github.com/tom4711/trainarena/actions/workflows/ci.yml/badge.svg)](https://github.com/tom4711/trainarena/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/tom4711/trainarena)](https://github.com/tom4711/trainarena/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/tom4711/trainarena/total)](https://github.com/tom4711/trainarena/releases)
[![Platform](https://img.shields.io/badge/platform-Windows%20%7C%20Linux%20%7C%20macOS-lightgrey)](https://github.com/tom4711/trainarena/releases)
[![.NET](https://img.shields.io/badge/.NET-11-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/download)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

<p align="center">
  <img src="docs/brand/banner.png" alt="TrainArena — Live-Quiz für Ausbildung" width="820" />
</p>

Self-hosted Live-Quiz für **Ausbilder ↔ Azubis** (LAN-first, Kahoot-Alternative).

Ein ASP.NET-Core-Prozess: Host/Editor (Razor) · Player (HTML/JS) · SignalR · SQLite. Wie der Code aufgebaut ist, steht in der [Architekturübersicht](docs/architecture.md).

## Schnellstart

Voraussetzung: [.NET 11 SDK](https://dotnet.microsoft.com/download).

```bash
dotnet run --project src/TrainArena
```

Dann im Browser — am besten über die **LAN-IP** (nicht nur `localhost`), damit Handys den QR-Link erreichen:

| Rolle | URL |
|------|-----|
| Host (Ausbilder) | `http://<lan-ip>:5175/` |
| Spieler (Azubi) | `http://<lan-ip>:5175/player/` oder QR vom Host |
| Editor | `http://<lan-ip>:5175/Editor` |

1. Host: Quiz wählen → optional Power-Ups, Auto-Weiter, Async-Rennen oder Prüfungsmodus → **Raum erstellen** → Code/QR zeigen  
2. Spieler: Code scannen oder eingeben + Nickname → warten  
3. Host: **Quiz starten** → nach jeder Frage **Weiter**, oder beim Raumerstellen **Automatisch weiter** (3/5/10 s nach der Rangliste, standardmäßig aus)

### Screenshots

| | |
|:--|:--|
| ![Host: Neue Runde mit Spielmodus und Power-Ups](docs/screenshots/01-host-setup-powerups.png) | ![Host-Lobby mit Code, QR und Spielern](docs/screenshots/02-host-lobby.png) |
| *Host: Quiz, Spielmodus, Power-Ups und Auto-Weiter* | *Lobby: Raumcode, QR, verbundene Spieler* |
| ![Spieler: Beitritt (mobil)](docs/screenshots/03-player-join.png) | ![Host: Live-Frage mit Arena-Power-Ups](docs/screenshots/04-host-live-question.png) |
| *Spieler: Code + Nickname (mobil)* | *Host live: Frage, Timer, Team-Boost / Zeit+5* |
| ![Spieler: Frage mit Power-Ups](docs/screenshots/05-player-question-powerups.png) | ![Spieler: Schild-FX](docs/screenshots/06-player-shield-fx.png) |
| *Spieler: Frage inkl. Störimpuls & Shield* | *Arena-FX: Schild aktiv* |
| ![Editor: Fragetext mit Code-Vorschau](docs/screenshots/07-editor-code-preview.png) | |
| *Editor: Live-Vorschau wie bei Teilnehmern (Syntax-Highlighting)* | |

### Firewall / LAN / UX

- Port freigeben (Dev-Standard: **5175**, siehe `src/TrainArena/Properties/launchSettings.json`).
- Host-Seite über `http://<deine-lan-ip>:5175` öffnen — `localhost` im QR funktioniert auf dem Handy nicht.
- Host und Player sind für Desktop und Mobile ausgelegt; große Arena-/Power-Up-Effekte nutzen Full-Screen-Overlays (`prefers-reduced-motion` wird respektiert).

### Zugriff im LAN (Host, Editor, Spieler)

Azubis sind im selben Netz wie der Host-Rechner. Deshalb gilt:

- **Spieler** (`/player/`) sind für alle offen.
- **Host-Seite, Editor und `/api/*`** (inkl. „Server beenden“) funktionieren nur **am Host-Rechner selbst** — egal ob über `localhost` oder die LAN-IP. Andere Geräte landen auf einer Anmeldeseite.
- Andere **Webseiten**, die im Browser des Host-Rechners offen sind, können weder den Server beenden noch sich mit dem Spiel verbinden. Der freie Zugang am Host-Rechner gilt deshalb nur über `localhost`, eine IP-Adresse oder den Rechnernamen (auch mit `.local`); über einen anderen Namen ist die Admin-PIN nötig.
- Soll der Host auch von einem anderen Gerät (Tablet, zweiter Laptop) bedienbar sein, beim Start eine **Admin-PIN** setzen: `TRAINARENA_ADMIN_PIN=482913`. Nach fünf falschen Versuchen ist die Anmeldung für eine Minute gesperrt; lieber 6+ Stellen wählen.
- Der Raumcode allein reicht nicht, um den Host zu übernehmen: Host und Spieler bekommen beim Beitritt ein geheimes Token, das beim Neuladen oder Reconnect mitgeschickt wird. Ein verbundener Spieler kann nicht unter seinem Nickname „gekapert“ werden; ein getrennter Spieler kann seinen Platz auch ohne Token zurückholen.
- **Docker:** Im Container sieht jeder Zugriff „fremd“ aus. Ohne PIN bleibt der Host dort deshalb für alle offen (mit Warnung im Startlog) — für den Unterricht `TRAINARENA_ADMIN_PIN` in `docker-compose.yml` setzen.

### Einstellungen

Alles ist optional. Kurznamen gibt es nur als Umgebungsvariable; die Optionen im Abschnitt `TrainArena` lassen sich in `appsettings.json` oder als Umgebungsvariable `TrainArena__<Name>` setzen und haben Vorrang vor dem Kurznamen. Bei einem ungültigen Wert startet die App nicht und nennt die Einstellung.

| Umgebungsvariable | Option in `TrainArena` | Standard | Bedeutung |
|-------------------|------------------------|----------|-----------|
| `TRAINARENA_ADMIN_PIN` | `AdminPin` | keine | PIN für Host und Editor auf anderen Geräten, mindestens **4** Zeichen |
| `TRAINARENA_DB` | `Database` | `trainarena.db` im Datenordner | Pfad der SQLite-Datei |
| `TRAINARENA_KEYS` | `KeyDirectory` | Standard von ASP.NET Core | Ordner für die Schlüssel, die Editor-Formulare absichern (im Docker-Image `/data/keys`) |
| – | `AdminOpenWithoutPin` | `false`, im Container `true` | Host und Editor ohne PIN für alle Geräte öffnen |
| – | `RoomRetentionMinutes` | `30` | Wie lange beendete und verlassene Räume wieder aufrufbar bleiben (1–1440 Minuten) |
| `ASPNETCORE_URLS` | – (`urls`) | `http://0.0.0.0:5175` | Adresse und Port; ist der Port belegt, nimmt die App den nächsten freien |

### Daten

Quizzes liegen in SQLite (`trainarena.db` neben der App, EF Core). Beim ersten Start wird **Ausbildung Basics** geseedet. Fragebilder unter `wwwroot/uploads/` (max. **2 MB**, JPEG/PNG/WebP/GIF).

```bash
dotnet test TrainArena.sln
```

Browser-Test (Playwright, Chromium): spielt eine normale Runde, ein Async-Rennen und eine Prüfung durch und startet die App dafür selbst.

```bash
cd tests/e2e && npm ci && npx playwright install chromium
npm test
```

### Import CSV / JSON, Export und Duplizieren

Im Editor unter einem Quiz: **Import CSV / JSON**. In der Quiz-Liste lädt **Exportieren** ein Quiz als JSON-Quiz-Pack herunter (inkl. Bilder, Erklärungen, Tags und Punkte — genau das Import-Format, also zum Teilen mit anderen Ausbildern oder als Backup). **Duplizieren** legt eine vollständige Kopie „… (Kopie)“ an. Beispiele: [`docs/quizzes/`](docs/quizzes/).

**TrainArena-CSV** (Header-Zeile Pflicht):

```csv
Question,OptionA,OptionB,OptionC,OptionD,OptionE,OptionF,Correct,TimeLimitSeconds
Wie viele Bundesländer?,14,15,16,17,,,C,20
Zwei Antworten?,Ja,Nein,,,,,A,15
```

Mindestens **zwei** der Spalten `OptionA`…`OptionF` ausfüllen (ohne Lücken dazwischen); `OptionE` / `OptionF` optional für 5–6 Antworten.

`Correct`: Buchstabe `A`–`F` oder Index `0`–`5` (auch `1`–`6`). `TimeLimitSeconds` optional (Default 20). Ohne die Spalte `Typ` (siehe unten) entstehen Multiple-Choice-Fragen.

Trennzeichen darf Komma, Semikolon oder Tabulator sein, der Zeichensatz UTF-8 oder Windows-1252. CSV-Dateien aus deutschem Excel lassen sich also direkt importieren. Zellen in Anführungszeichen dürfen Zeilenumbrüche enthalten.

**Kahoot-ähnlich:** Excel-Vorlage als CSV speichern mit Spalten `Question`, `Answer 1`…`Answer 6` (mindestens zwei ausgefüllt), `Time limit`, `Correct answer(s)` (1-basiert). Kein natives `.xlsx` — bei Bedarf vorher als CSV exportieren. Ungültige Zeilen werden übersprungen.

**JSON-Quiz-Pack:** Wurzel entweder als Objekt mit `questions[]` oder als **direktes Fragen-Array** `[{ ... }, ...]`. JSON-Kommentare und nachgestellte Kommas sind erlaubt. Vollständiges Beispiel-Quiz: [`docs/quizzes/csharp-grundlagen-programmierung.json`](docs/quizzes/csharp-grundlagen-programmierung.json).

```json
{
  "title": "Optional — nur Metadaten, Quiz-Titel im Editor bleibt unverändert",
  "questions": [
    {
      "text": "Welcher Typ ist für Ganzzahlen gedacht?",
      "displayKind": "mc",
      "options": ["int", "double", "bool", "string"],
      "correctIndex": 0,
      "timeLimitSeconds": 20,
      "explanation": "Optional — nach Auflösung / im Fragen-Review",
      "tags": ["typen", "csharp"],
      "points": 5,
      "image": {
        "fileName": "diagramm.png",
        "contentType": "image/png",
        "base64": "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg=="
      }
    },
    {
      "text": "C# ist statisch typisiert.",
      "displayKind": "trueFalse",
      "correctIndex": 0
    },
    {
      "text": "Was ist x?\n\n```csharp\nint x = 5;\n```",
      "options": ["5", "0", "10", "null"],
      "correctIndex": 0
    }
  ]
}
```

| Feld | Pflicht | Beschreibung |
|------|---------|--------------|
| `text` | ja | Fragetext (mehrzeilig ok). Code als Markdown-Fence im Text, z. B. ` ```csharp ` … ` ``` ` |
| `displayKind` | nein | `mc` (Standard), `trueFalse` (auch `true_false`, `tf`, `wahrfalsch`, `wahr_falsch`), `multi` (Mehrfachauswahl; auch `multiselect`, `mehrfachauswahl`), `order` (Sortieren; auch `ordering`, `sortieren`, `reihenfolge`), `text` (Code-Output/Freitext; auch `code`, `freitext`), `estimate` (Schätzen; auch `schaetzen`, `schätzen`), `poll` (Umfrage; auch `umfrage`) oder `wordcloud` (Wortwolke; auch `wortwolke`) |
| `target` | bei `estimate` | Zielwert der Schätzfrage |
| `tolerance` | bei `estimate` | erlaubte Abweichung vom Zielwert (`0` = genau treffen) |
| `unit` | nein | nur `estimate`: optionale Einheit, z. B. `Hosts` |
| `options` | bei `mc` | 2–6 Strings, **ohne Lücken** in der Liste. Bei `trueFalse` entfallen — es werden automatisch `Wahr` / `Falsch` gesetzt |
| `correctIndex` | bei `mc` und `trueFalse` | **0-basierter** Index der richtigen Option |
| `ignoreCase` | nein | nur `text`: `true` = Groß-/Kleinschreibung egal (Standard: exakt) |
| `correctIndexes` | bei `multi` | 0-basierte Indizes **aller** richtigen Optionen, z. B. `[0, 2]` (mindestens eine) |
| `timeLimitSeconds` | nein | 5–120; sonst **20** |
| `explanation` | nein | Freitext (wird bei >2000 Zeichen gekürzt) |
| `tags` | nein | String-Array für Themen-Filter beim Host (Prüfungsmodus) |
| `points` | nein | IHK-Gewichtung im Prüfungsmodus: `> 0` = Gewicht, `0`/fehlend = gleichmäßig (Summe der gespielten Fragen → 100 Punkte) |
| `image` | nein | `base64` (roh oder `data:image/png;base64,...`), JPEG/PNG/WebP/GIF, max. **2 MB**. Das Format wird am Inhalt erkannt; `fileName` und `contentType` sind nur informativ |

Bei `text` sind die 1–6 `options` die **akzeptierten Antworten**; die Spieler tippen ihre Antwort ein und sehen die Lösung erst bei der Auflösung. Gewertet wird exakt (Leerzeichen am Anfang/Ende egal), mit `ignoreCase` ohne Groß-/Kleinschreibung. `poll` hat 2–6 `options` ohne richtige Antwort, `wordcloud` braucht keine `options`; beide geben **keine Punkte**, beeinflussen keine Streaks und zählen im Prüfungsmodus nicht mit.

Bei `order` stehen 3–6 `options` **in der richtigen Reihenfolge**; jeder Raum zeigt sie gemischt, die Spieler tippen sie der Reihe nach an. Gewertet wird nur die komplett richtige Reihenfolge, 50/50 gibt es dafür nicht.

Bei `estimate` tippen die Spieler eine Zahl. Richtig ist `|Antwort − target| ≤ tolerance`. Die Auflösung zeigt den Zielwert und wer am nächsten lag. Freitext bleibt eine exakte Zeichenkette; Schätzen ist ein eigener Typ. 50/50 gibt es dafür nicht. Im Prüfungsmodus zählt die Frage wie die anderen Typen richtig oder falsch.

Ungültige Fragen werden übersprungen; gültige werden trotzdem importiert (Hinweis mit Anzahl und Grund der übersprungenen Einträge). Erlaubt sind höchstens **1000** Zeichen im Fragetext, **400** je Antwort und **400** für alle Tags zusammen.

Host und Player rendern Code-Fences mit Syntax-Highlighting (Prism, lokal unter `wwwroot/lib/prism/`).

**Editor (zusätzlich zum Import):** Fragetyp **Multiple Choice** (2–6 Optionen, genau eine richtig), **Wahr/Falsch**, **Mehrfachauswahl** (2–6 Optionen, mehrere richtig; gewertet wird nur die exakt richtige Auswahl, wie bei der IHK) **Sortieren** (3–6 Begriffe in richtiger Reihenfolge eintragen), **Code-Output / Freitext**, **Schätzen** (Zielwert, Toleranz, optional Einheit), **Umfrage** oder **Wortwolke**; optionale **Erklärung**, **Themen-Tags** und **IHK-Punkte**. **50/50** skaliert mit der Antwortanzahl: bei ≥4 Optionen zwei falsche ausblenden, bei 3 eine; bei 2 Optionen deaktiviert. Bei Mehrfachauswahl bleibt immer mindestens eine falsche Option sichtbar.

**CSV:** optionale Spalte `Typ` (`mc`, `multi`, …). Bei `multi` enthält die Richtig-Spalte alle richtigen Optionen, z. B. `A;C`; bei `order` bleibt sie leer und die Optionen stehen in richtiger Reihenfolge. Bei `estimate` stehen Zielwert und Toleranz in `OptionA`/`OptionB` oder in den Spalten `Zielwert`/`Toleranz`; `OptionC` bzw. `Einheit` ist optional. Ohne `Typ`-Spalte zählt wie bisher nur die erste Angabe.

## Download (self-contained)

Ohne .NET-SDK und ohne Docker: unter [Releases](https://github.com/tom4711/trainarena/releases) das passende Archiv laden.

| Plattform | Archiv |
|-----------|--------|
| Windows x64 | `trainarena-win-x64.zip` |
| Linux x64 | `trainarena-linux-x64.tar.gz` |
| macOS (Apple Silicon + Intel) | `trainarena-osx-universal.dmg` (`TrainArena.app`) |

Windows/Linux: Archiv entpacken, Binary starten (`TrainArena.exe` bzw. `./TrainArena`). **macOS:** DMG öffnen, `TrainArena.app` auf **Programme** ziehen, Image auswerfen, App aus Programme starten. Danach Browser auf `http://<lan-ip>:5175/`. Firewall-Port **5175** freigeben. SQLite liegt standardmäßig neben der App (`trainarena.db`); unter macOS `.app` in `~/Library/Application Support/TrainArena/`. Optional `TRAINARENA_DB` setzen. Kurzfassung: [`docs/macos-starten.txt`](docs/macos-starten.txt).

**macOS:** Releases werden in CI als Universal Binary mit Developer ID signiert und notarized; das DMG ist ebenfalls signiert, notarized und gestapelt (Secrets siehe [`docs/MACOS_SIGNING.md`](docs/MACOS_SIGNING.md)).

Release bauen: Git-Tag `v*` pushen (z. B. `git tag v1.0.1 && git push origin v1.0.1`) — Workflow **Release** erzeugt die Archive. Trockenlauf: Actions → **Release** → **Run workflow**.

## Docker (LAN self-host)

Voraussetzung: Docker + Docker Compose.

```bash
docker compose up --build -d
```

Dann wie oben über `http://<lan-ip>:5175/` (Host/Player/Editor). Port-Mapping: **5175→8080** im Container.

Persistenz:

| Volume | Inhalt |
|--------|--------|
| `trainarena-data` | SQLite (`TRAINARENA_DB=/data/trainarena.db`) und Schlüssel für Editor-Formulare (`TRAINARENA_KEYS=/data/keys`) |
| `trainarena-uploads` | Fragebilder unter `/app/wwwroot/uploads` |

`docker compose ps` zeigt „healthy“, sobald App und Datenbank erreichbar sind (`/health`).

Stoppen: `docker compose down` (Volumes bleiben). Volumes mit löschen: `docker compose down -v`.

## Features (aktueller Stand)

- Editor mit den Fragetypen **Multiple Choice** (2–6 Optionen, 1 richtig), **Wahr/Falsch**, **Mehrfachauswahl** (mehrere richtig, Alles-oder-nichts wie bei der IHK), **Sortieren** (3–6 Begriffe in Reihenfolge bringen), **Code-Output** (Antwort eintippen, z. B. die Ausgabe eines Code-Schnipsels), **Umfrage** und **Wortwolke** (beide ohne Punkte, Ergebnis als Balken bzw. Wortwolke am Beamer); optionale Bilder, Erklärungen und Themen-Tags; bestehende Fragen inline bearbeiten (inkl. Typwechsel)
- CSV- / Kahoot-ähnlicher Import sowie JSON-Quiz-Pack (inkl. Erklärung/Tags/Punkte)
- Host-Raum + Code/QR-Join, Live-Runde, Server-Timer, Rangliste; nach dem Finale zeigt der Host ein **Fragen-Review** (Anteil richtig, Antwortverteilung, Erklärung/Tags); **Ergebnisse als CSV** (Rang, Punkte, im Prüfungsmodus IHK-Punkte/Note, richtig/falsch je Frage) für die Ausbildungsdokumentation — Excel-tauglich mit `;`
- **Pause:** während einer laufenden Frage hält der Host mit **⏸ Pause** die Uhr an (z. B. um etwas zu erklären); Antworten und Power-Ups (auch die Arena-Events des Hosts) sind dann gesperrt. **▶ Fortsetzen** läuft mit der Restzeit weiter, der Speed-Bonus zählt die Pause nicht mit. (Nicht im Async-Rennen.)
- **Gemeinsame Auflösung:** Handys zeigen nach dem Antworten nur „Gesendet“; Lösung, eigenes Ergebnis und Punkte erscheinen für alle gleichzeitig, zwei Sekunden später folgt die Rangliste mit Bewegung. Nach der letzten Frage bleibt sie verdeckt, bis das Podest den Sieger zeigt. Am Ende steht ein **Siegerpodest** (nicht im Prüfungsmodus)
- **Auto-Advance:** optional beim Raumerstellen — nach der Rangliste automatisch weiter (3/5/10 s; Host kann weiterhin manuell **Weiter** drücken)
- **Async-Rennen:** optional beim Raumerstellen — jeder Spieler bekommt die Fragen in **eigener Reihenfolge** (Shuffle) und mit **eigenem Timer**; der Host sieht Live-Punkte und Fortschritt **x/n** (ohne Fragetext). **Nicht kombinierbar** mit Prüfungsmodus oder Auto-Advance. Power-Ups inkl. Störimpuls gelten wie im Sync-Modus; das Rennen endet automatisch, wenn **alle** fertig sind → Abschluss-Rangliste und dasselbe **Fragen-Review** wie im Sync-Modus (Quiz-Reihenfolge, Timeouts zählen nicht als Antwort).
- **Prüfungsmodus (IHK):** optional beim Raumerstellen — ohne Power-Ups, optionale Themen-Filter (ODER), Punkte/Note nach IHK-Schema (100-Punkte-Skala); Erklärungen erst im Review, nicht live während der Frage
- Classroom-Größe ~≤40, ein Prozess
- **Power-Ups** (siehe unten); optionale **Host-Musik** und **Player-SFX** (Mute/Lautstärke); self-contained Releases für **Windows / Linux / macOS**

## Power-Ups

Beim **Raum erstellen** kann der Host Power-Ups aktivieren, Starter-Anzahlen setzen und die Streak-Belohnung konfigurieren (Standard: alle 2 richtigen Antworten ein zufälliges Spieler-Power-Up).

### Spieler

Während einer offenen Frage (vor der eigenen Antwort), inkl. Inventar-Buttons und Aktivierungs-/Effekt-Animationen:

| Power-Up | Wirkung |
|----------|---------|
| **50/50** | Falsche Optionen ausblenden (2 bei ≥4 Antworten, 1 bei 3; nicht bei Wahr/Falsch) |
| **Double** | Nächste richtige Antwort ×2 |
| **Extra-Zeit** | +5 s Fragezeit (einmalig pro Frage für den Raum; wer zu spät kommt, behält sein Power-Up) |
| **Shield** | Blockt den nächsten **Störimpuls** gegen dich und wird dabei verbraucht |
| **Störimpuls** | Angriff auf einen Gegner (Zielwahl oder zufällig): nächste Antwort des Ziels zählt 0 Punkte / kein Streak — außer Schild blockt |

Self-Effects (50/50, Double, Extra-Zeit) sind pro Frage exklusiv; Störimpuls ist davon getrennt und mit ihnen kombinierbar.

### Host (Arena)

Während einer offenen Frage (ein Event pro Frage, serverseitig):

| Power-Up | Wirkung |
|----------|---------|
| **Team-Boost** | Alle Punkte dieser Frage ×1,5 |
| **Zeit +5** | Fragezeit um 5 s verlängern |

### Arena-FX

Wettbewerbs-Power-Ups (Schild / Störimpuls) senden Full-Screen-Overlays an Host und Spieler: Schild aktiv, Schild zerstört, Angriff ausgelöst, Treffer, Geblockt. Punkte, Inventar und Timer werden **nur auf dem Server** berechnet; die UI spiegelt den Stand.

## Scope vs Non-Goals

**Im Scope:** self-host (LAN / Docker / native Releases), Classroom, Editor, Live-Runde, Auto-Advance, Async-Rennen, Prüfungsmodus (IHK), Power-Ups inkl. Arena-FX.

**Nicht im Scope:** öffentliche Demo-/Cloud-Hosting-Instanz · App-Store · Marketplace · Aula-Scale · SSO.

## Datenbank-Schema (EF-Core-Migrations)

Das Schema wird beim Start per `Database.Migrate()` aktuell gehalten. Ältere Datenbanken (vor den Migrations, erstellt mit `EnsureCreated`) werden einmalig auf den Stand von `InitialCreate` gebracht und als migriert markiert; Daten bleiben erhalten.

Schemaänderung: Entity und `AppDbContext` anpassen, dann

```bash
dotnet tool install --global dotnet-ef
dotnet ef migrations add <Name> --project src/TrainArena --output-dir Data/Migrations
```

## CI / Release

| Workflow | Trigger | Inhalt |
|----------|---------|--------|
| **CI** (`.github/workflows/ci.yml`) | PR + Push `main` | `dotnet restore` / `build` / `test` |
| **CI** Docker-Job | PR + Push `main` | Image mit MinVer-Version bauen, per Compose starten, `/health` prüfen und den Browser-Test (`tests/e2e`) dagegen laufen lassen (kein Registry-Push) |
| **Release** (`.github/workflows/release.yml`) | Tag `v*` (oder manuell) | self-contained Publish; macOS auf `macos-15` mit Developer-ID-Signatur + Notary, Download als DMG (siehe `docs/MACOS_SIGNING.md`) |

### Versionierung

[MinVer](https://github.com/adamralph/minver) liest SemVer aus Git-Tags mit Prefix `v` (z. B. `v1.3.0`). CI/Release checken mit `fetch-depth: 0`. Die Version steht im Binary, unter `/health` (`version`) und dezent in Host-, Editor- und Player-UI.

```bash
git tag v1.0.0
git push origin v1.0.0   # baut Release-Assets mit Version 1.0.0
```

Zwischen Tags: `1.0.1-alpha.0.N` (Höhe seit dem letzten Tag). Docker lokal: `docker build --build-arg APP_VERSION=1.0.0 .` (ohne Arg: `0.0.0`).

## Cloud Agent

Das Cursor-Environment ist dashboard-managed. `install` führt
[`scripts/cloud-agent-install.sh`](scripts/cloud-agent-install.sh) aus (.NET SDK 11 in `~/.dotnet`, optional `dotnet restore`).

## Audio

Optional, lokal unter `wwwroot/audio/` (kein CDN):

- **Host:** leise Hintergrundmusik (Loop) nach „Raum erstellen“; Mute + Lautstärke im Footer (Persistenz in `localStorage`)
- **Spieler:** kurze SFX für richtig/falsch (in der Runde erst mit der Auflösung) und Power-Ups (Activate / Hit / Block); Mute auf der Join-Seite

Quellen und Lizenzen: [`docs/ATTRIBUTION.md`](docs/ATTRIBUTION.md).

## Lizenz

MIT — siehe [LICENSE](LICENSE). Audio-Drittanbieter: siehe [`docs/ATTRIBUTION.md`](docs/ATTRIBUTION.md).
