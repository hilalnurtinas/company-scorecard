// Üretilen API tiplerinin (src/api/schema.d.ts) contracts/openapi.json ile güncel olduğunu doğrular.
// Geçici bir dizine yeniden üretir, işlenmiş dosyayla karşılaştırır, geçici dizini her durumda siler.
import { execFileSync } from 'node:child_process';
import { mkdtempSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const webDir = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const committed = resolve(webDir, 'src/api/schema.d.ts');
const tmp = mkdtempSync(join(tmpdir(), 'scorecard-api-'));

let code = 0;
try {
    const generated = join(tmp, 'schema.d.ts');
    execFileSync(
        resolve(webDir, 'node_modules/.bin/openapi-typescript'),
        [resolve(webDir, '../contracts/openapi.json'), '--output', generated],
        { stdio: ['ignore', 'ignore', 'inherit'] },
    );
    if (readFileSync(generated, 'utf8') !== readFileSync(committed, 'utf8')) {
        console.error(
            'src/api/schema.d.ts contracts/openapi.json ile uyuşmuyor — pnpm --dir web run gen:api',
        );
        code = 1;
    } else {
        console.log('API tipleri güncel');
    }
} finally {
    rmSync(tmp, { recursive: true, force: true });
}
process.exit(code);
