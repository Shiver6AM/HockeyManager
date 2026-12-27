import { defineConfig } from 'vitest/config';

export default defineConfig({
  test: {
    include: ['packages/*/test/**/*.test.ts', 'tools/tests/*.test.ts'],
    testTimeout: 60_000,
    hookTimeout: 60_000,
    setupFiles: process.env.TEST_MAP ? ['tools/tests/record.ts'] : [],
  },
});
