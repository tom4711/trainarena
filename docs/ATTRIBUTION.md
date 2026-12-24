# Attribution — Audio

TrainArena bundles local audio under `src/TrainArena/wwwroot/audio/` (no CDN required).

| File | Role | License | Source |
|------|------|---------|--------|
| `bgm-host.ogg` | Host background loop | [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/) | *Heavenly Loop* by [isaiah658](https://opengameart.org/content/heavenly-loop) (OpenGameArt) — slightly quieter re-encode for classroom use |
| `sfx-correct.ogg` | Player: richtige Antwort | CC0 (TrainArena original) | Generated sine tones (ffmpeg) |
| `sfx-wrong.ogg` | Player: falsche / 0 Punkte | CC0 (TrainArena original) | Generated sine tones (ffmpeg) |
| `sfx-powerup.ogg` | Player: Power-Up aktiv / Angriff | CC0 (TrainArena original) | Generated sine tones (ffmpeg) |
| `sfx-hit.ogg` | Player: Treffer / Schild bricht | CC0 (TrainArena original) | Generated sine tones (ffmpeg) |
| `sfx-block.ogg` | Player: Schild blockt | CC0 (TrainArena original) | Generated sine tones (ffmpeg) |

CC0 requires no attribution; credit is listed here for transparency.

# Attribution — Fonts

TrainArena bundles its UI fonts under `src/TrainArena/wwwroot/fonts/` (no CDN, works offline in the LAN).

| File | Role | License | Source |
|------|------|---------|--------|
| `inter-latin-wght-normal.woff2` | Body text (variable weight) | [SIL OFL 1.1](../src/TrainArena/wwwroot/fonts/OFL-Inter.txt) | [Inter](https://github.com/rsms/inter) via `@fontsource-variable/inter` 5.3.0 |
| `space-grotesk-latin-wght-normal.woff2` | Headings, timer, room code | [SIL OFL 1.1](../src/TrainArena/wwwroot/fonts/OFL-SpaceGrotesk.txt) | [Space Grotesk](https://github.com/floriankarsten/space-grotesk) via `@fontsource-variable/space-grotesk` 5.3.0 |

# Attribution — SignalR client

| File | Role | License | Source |
|------|------|---------|--------|
| `signalr.min.js` | Live connection between browser and server (host and player) | [MIT](../src/TrainArena/wwwroot/lib/signalr/LICENSE.txt) | npm `@microsoft/signalr` 11.0.0, `dist/browser/signalr.min.js` |

It lives under `src/TrainArena/wwwroot/lib/signalr/` (no CDN, works offline in the LAN). Update it together with the .NET major version of the server.
