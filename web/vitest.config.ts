import { defineConfig, mergeConfig } from 'vitest/config';
import viteConfig from './vite.config.ts';

// Determinizm (docs/testing.md): sabit saat dilimi; `vitest run` doğrudan çağrılsa da geçerli.
process.env.TZ = 'Europe/Istanbul';

export default mergeConfig(
  viteConfig,
  defineConfig({
    test: {
      environment: 'jsdom',
      setupFiles: ['./src/test/setup.ts'],
      include: ['src/**/*.test.{ts,tsx}'],
      restoreMocks: true,
      unstubGlobals: true,
      watch: false,
    },
  }),
);
