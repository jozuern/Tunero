// Runs once before the browser tests: they test dist/, which `astro preview` serves as it is. A dist/ built before the
// last change of the site or of what it reads from the app tested the old site and passed, while CI, which builds
// first, failed (2026-12-17). So a dist/ older than any of those files stops the run here and says what to do.
import { readdirSync, statSync } from 'node:fs';
import { join, relative } from 'node:path';

const site = join(import.meta.dirname, '..');
const repo = join(site, '..');
// What `npm run build` reads: the site itself and the app's files it takes facts from (as in pages.yml's paths).
const inputs = [
  join(site, 'src'),
  join(site, 'public'),
  join(site, 'astro.config.mjs'),
  join(site, 'package-lock.json'),
  join(repo, 'README.md'),
  join(repo, 'CHANGELOG.md'),
  join(repo, 'docs', 'not-included.md'),
  join(repo, 'docs', 'vm-test-plan.md'),
  join(repo, 'docs', 'screenshots'),
  join(repo, 'src', 'Optimizer.Core', 'Catalog'),
  join(repo, 'src', 'Optimizer.Core', 'Findings'),
  join(repo, 'src', 'Optimizer.App', 'Resources'),
];

function newest(path: string): { file: string; time: number } | undefined {
  let stat;
  try {
    stat = statSync(path);
  } catch {
    return undefined;
  }
  if (!stat.isDirectory()) return path.endsWith('.test.ts') ? undefined : { file: path, time: stat.mtimeMs };
  let best: { file: string; time: number } | undefined;
  for (const name of readdirSync(path)) {
    const found = newest(join(path, name));
    if (found && (!best || found.time > best.time)) best = found;
  }
  return best;
}

export default function freshBuild() {
  const built = newest(join(site, 'dist', 'index.html'));
  if (!built) throw new Error('No dist/: run npm run build before the browser tests.');
  for (const input of inputs) {
    const found = newest(input);
    if (found && found.time > built.time)
      throw new Error(`dist/ is older than ${relative(repo, found.file)}: run npm run build before the browser tests, or they test the old site.`);
  }
}
