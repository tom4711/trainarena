# Beispiel-Quizzes

Import im Editor unter einem Quiz: **Import CSV / JSON**.

| Datei | Format | Hinweis |
|-------|--------|---------|
| [csharp-grundlagen-programmierung.json](./csharp-grundlagen-programmierung.json) | JSON | Fragetypen, Code-Fences (` ```csharp `), optional Base64-Bilder |
| [csharp-grundlagen-programmierung.csv](./csharp-grundlagen-programmierung.csv) | CSV | Nur Multiple Choice (ohne Code-Highlight-Fences) |

## JSON-Schema (kurz)

```json
{
  "title": "Optional",
  "questions": [
    {
      "text": "Frage mit optionalem\n\n```csharp\nint x = 1;\n```",
      "displayKind": "mc",
      "options": ["A", "B", "C", "D"],
      "correctIndex": 0,
      "timeLimitSeconds": 20,
      "explanation": "Optional — nach Auflösung / in der Prüfungs-Review",
      "tags": ["typen", "csharp"],
      "points": 5,
      "image": { "fileName": "x.png", "contentType": "image/png", "base64": "..." }
    },
    {
      "text": "Aussage…",
      "displayKind": "trueFalse",
      "correctIndex": 0
    },
    {
      "text": "Welche Typen sind Werttypen?",
      "displayKind": "multi",
      "options": ["int", "string", "bool", "object"],
      "correctIndexes": [0, 2]
    },
    {
      "text": "OSI-Schichten von unten nach oben?",
      "displayKind": "order",
      "options": ["Bitübertragung", "Sicherung", "Vermittlung", "Transport"]
    },
    {
      "text": "Wie viele nutzbare Hosts hat ein /26-Netz?",
      "displayKind": "estimate",
      "target": 62,
      "tolerance": 0,
      "unit": "Hosts"
    }
  ]
}
```

`displayKind`: `mc` (Default), `trueFalse` oder `multi` (Mehrfachauswahl, richtige Optionen in `correctIndexes`; gewertet wird nur die exakt richtige Auswahl) `order` (Sortieren: 3–6 Optionen in richtiger Reihenfolge, im Spiel gemischt), `text` (Code-Output: `options` = akzeptierte Antworten, exakt bzw. mit `"ignoreCase": true`), `estimate` (Schätzen: `target` und `tolerance`, optional `unit`; richtig innerhalb des Toleranzbands), `poll` (Umfrage, ohne Punkte) oder `wordcloud` (Wortwolke, ohne `options`, ohne Punkte). Bilder max. 2 MB (JPEG/PNG/WebP/GIF).

Optional: `explanation`, `tags` (Themen-Filter beim Host), `points` (IHK-Gewicht im Prüfungsmodus; 0 = gleichmäßig, Summe der gespielten Fragen wird auf 100 normiert).
