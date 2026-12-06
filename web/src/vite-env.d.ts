/// <reference types="vite/client" />

interface ImportMetaEnv {
  /** API kökü; boşsa aynı köken (vite dev/preview /api'yi proxy'ler). */
  readonly VITE_API_BASE_URL?: string;
  /** '1' → animasyon ve geçişler kapalı (docs/testing.md, Determinism). */
  readonly VITE_REDUCED_MOTION?: string;
}

interface ImportMeta {
  readonly env: ImportMetaEnv;
}
