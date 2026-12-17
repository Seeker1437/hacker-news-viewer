import angular from '@analogjs/vite-plugin-angular';
import { defineConfig } from 'vitest/config';

// "npm test" (the Angular CLI) stays the reference run. This config lets a tool that drives
// Vitest directly run the same specs: Stryker for mutation testing.
export default defineConfig({
  plugins: [angular({ tsconfig: 'tsconfig.spec.json' })],
  test: {
    globals: true,
    environment: 'jsdom',
    include: ['src/**/*.spec.ts'],
    setupFiles: ['vitest.setup.ts'],
  },
});
