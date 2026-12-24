import { tmpdir } from "node:os";
import path from "node:path";
import { defineConfig } from "@playwright/test";

// TRAINARENA_URL: test an app that already runs (CI uses the container).
const url = process.env.TRAINARENA_URL;

export default defineConfig({
  testDir: ".",
  timeout: 60_000,
  expect: { timeout: 10_000 },
  forbidOnly: Boolean(process.env.CI),
  reporter: "list",
  use: {
    baseURL: url || "http://localhost:5198",
    browserName: "chromium",
    // Only for machines that bring their own Chromium.
    launchOptions: { executablePath: process.env.CHROMIUM_PATH || undefined },
  },
  webServer: url
    ? undefined
    : {
        command: "dotnet run --project ../../src/TrainArena --no-launch-profile",
        url: "http://localhost:5198/health",
        timeout: 120_000,
        env: {
          ASPNETCORE_ENVIRONMENT: "Development",
          ASPNETCORE_URLS: "http://localhost:5198",
          TRAINARENA_DB: path.join(tmpdir(), "trainarena-e2e.db"),
        },
      },
});
