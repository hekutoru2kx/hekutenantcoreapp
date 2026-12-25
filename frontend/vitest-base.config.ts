import { defineConfig } from 'vitest/config';

// Loaded by the Angular unit-test builder (angular.json → test → options.runnerConfig).
export default defineConfig({
  test: {
    // From Node 25, Node defines its own experimental global `localStorage`, which shadows
    // jsdom's and is unusable without --localstorage-file. Specs touching localStorage then
    // fail with "Cannot read properties of undefined". Turning Node's version off in the test
    // workers lets jsdom's be used again. Local dev and CI (.github/workflows, node-version 26.x)
    // both run Node 26 as of 2026-12-24.
    execArgv: ['--no-experimental-webstorage'],
  },
});
