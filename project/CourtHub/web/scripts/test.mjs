// Vitest loads itself twice, and then finds no tests, when Windows reports the folder with a lowercase drive
// letter (as the VS Code terminal does). Starting from the real path avoids that.
import { spawnSync } from 'node:child_process';
import { realpathSync } from 'node:fs';

const result = spawnSync(
  process.execPath,
  ['node_modules/@angular/cli/bin/ng.js', 'test', ...process.argv.slice(2)],
  { cwd: realpathSync.native('.'), stdio: 'inherit' },
);
process.exit(result.status ?? 1);
