// Tasarım sistemi → web/src/styles: tokens.json'dan tokens.css üretir, bundle.css'i kopyalar.
// Kullanım: node scripts/gen-tokens.mjs          (yazar)
//           node scripts/gen-tokens.mjs --check  (yazmaz; işlenmiş dosyalar güncel değilse çıkış 1)
import { readFileSync, writeFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const webDir = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const dsDir = resolve(webDir, '../docs/design/design-system/project');
const outDir = resolve(webDir, 'src/styles');

const tokens = JSON.parse(readFileSync(resolve(dsDir, 'tokens.json'), 'utf8'));
const colors = tokens.color.tokens;
// Spec 0026: gölgeler de temaya bağlıdır (koyu temada daha koyu); renklerle aynı biçimde açık/koyu üretilir.
const shadows = tokens.shadow?.tokens ?? [];

const decls = (pairs) => pairs.map(([name, value]) => `  --${name}: ${value};`).join('\n');
const light = [
    ...colors.map((t) => [t.name, t.value.light]),
    ...shadows.map((t) => [t.name, t.value.light]),
    ...tokens.spacing.tokens.map((t) => [t.name, t.value]),
    ...tokens.radius.tokens.map((t) => [t.name, t.value]),
    ...Object.entries(tokens.type.families).map(([name, value]) => [`font-${name}`, value]),
];
const dark =
    decls([...colors, ...shadows].map((t) => [t.name, t.value.dark])) + '\n  color-scheme: dark;';

const tokensCss = `/* ÜRETİLDİ — elle değiştirmeyin. Kaynak: docs/design/design-system/project/tokens.json
   Yeniden üret: pnpm --dir web run gen:styles */
:root {
${decls(light)}
}

@media (prefers-color-scheme: dark) {
  :root:not([data-theme='light']) {
${dark.replace(/^/gm, '  ')}
  }
}

:root[data-theme='dark'] {
${dark}
}
`;

const bundleCss =
    `/* KOPYA — elle değiştirmeyin. Kaynak: docs/design/design-system/project/components/bundle.css
   Yeniden üret: pnpm --dir web run gen:styles */
` + readFileSync(resolve(dsDir, 'components/bundle.css'), 'utf8');

const outputs = [
    [resolve(outDir, 'tokens.css'), tokensCss],
    [resolve(outDir, 'bundle.css'), bundleCss],
];

if (process.argv.includes('--check')) {
    const stale = outputs.filter(([path, content]) => {
        try {
            return readFileSync(path, 'utf8') !== content;
        } catch {
            return true;
        }
    });
    for (const [path] of stale) console.error(`güncel değil: ${path} — pnpm run gen:styles`);
    process.exit(stale.length ? 1 : 0);
}

for (const [path, content] of outputs) writeFileSync(path, content);
console.log('tokens.css ve bundle.css üretildi');
