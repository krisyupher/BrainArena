// Fails when a template or component uses a translation key that es.json or en.json doesn't have, or when the
// two files don't hold the same keys. A missing key shows up in the app as the raw key (e.g. "lobby.rows.x").
// Usage: npm run i18n:check
import { readFileSync, readdirSync, statSync } from 'node:fs';
import { join } from 'node:path';

const root = new URL('..', import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, '$1');
const langs = ['es', 'en'];
const files = Object.fromEntries(langs.map((l) => [l, JSON.parse(readFileSync(join(root, 'public/i18n', `${l}.json`), 'utf8'))]));

const flatten = (obj, prefix = '') =>
  Object.entries(obj).flatMap(([k, v]) => (v && typeof v === 'object' ? flatten(v, `${prefix}${k}.`) : [`${prefix}${k}`]));
const keys = Object.fromEntries(langs.map((l) => [l, new Set(flatten(files[l]))]));
const prefixes = Object.fromEntries(langs.map((l) => [l, new Set([...keys[l]].flatMap((k) => k.split('.').slice(1).map((_, i, a) => k.split('.').slice(0, i + 1).join('.') + '.')))]));

const sources = [];
const walk = (dir) => {
  for (const name of readdirSync(dir)) {
    const path = join(dir, name);
    if (statSync(path).isDirectory()) walk(path);
    else if (/\.(html|ts)$/.test(name) && !name.endsWith('.spec.ts')) sources.push(path);
  }
};
walk(join(root, 'src/app'));

const problems = [];
for (const l of langs) {
  for (const other of langs) {
    for (const k of keys[l]) if (!keys[other].has(k)) problems.push(`${other}.json is missing "${k}" (present in ${l}.json)`);
  }
}

// 'a.b.c' | transloco, translate('a.b.c'), and 'a.b.' + x | transloco (a dynamic suffix: the prefix must exist).
const literal = /'([a-zA-Z][\w-]*(?:\.[\w-]+)+)'\s*\|\s*transloco|translate\(\s*'([a-zA-Z][\w-]*(?:\.[\w-]+)+)'/g;
const dynamic = /'([a-zA-Z][\w-]*(?:\.[\w-]+)*\.)'\s*\+/g;
for (const file of sources) {
  const text = readFileSync(file, 'utf8');
  for (const m of text.matchAll(literal)) {
    const key = m[1] ?? m[2];
    for (const l of langs) if (!keys[l].has(key)) problems.push(`${l}.json is missing "${key}" (used in ${file.slice(root.length)})`);
  }
  for (const m of text.matchAll(dynamic)) {
    for (const l of langs) if (!prefixes[l].has(m[1])) problems.push(`${l}.json has no keys under "${m[1]}" (used in ${file.slice(root.length)})`);
  }
}

if (problems.length) {
  console.error([...new Set(problems)].join('\n'));
  process.exit(1);
}
console.log(`i18n OK: ${keys.es.size} keys in each language, every key used in src/app exists.`);
