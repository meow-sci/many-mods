import { existsSync, readFileSync, readdirSync, statSync } from 'node:fs';
import { join, resolve, relative, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';

const site = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const dist = join(site, 'dist');
const catalog = JSON.parse(readFileSync(join(site, 'src/generated/catalog.json'), 'utf8'));
const problems = [];
const origin = 'https://local.invalid';

function checkUrl(href, from = '/') {
  const url = new URL(href.replaceAll('&amp;', '&'), origin + from);
  if (url.origin !== origin) return;
  const file = join(dist, decodeURIComponent(url.pathname));
  if (!existsSync(file) || (statSync(file).isDirectory() && !existsSync(join(file, 'index.html')))) {
    problems.push(from + ' links to missing ' + url.pathname);
  }
}

function htmlFiles(directory) {
  return readdirSync(directory, { withFileTypes: true }).flatMap(entry => {
    const path = join(directory, entry.name);
    return entry.isDirectory() ? htmlFiles(path) : entry.name.endsWith('.html') ? [path] : [];
  });
}

for (const collection of catalog.collections) {
  checkUrl('/' + collection.id + '/');
  checkUrl(collection.guide);
  for (const part of collection.parts) {
    checkUrl('/' + collection.id + '/' + part.slug + '/');
    const expected = part.renderPlacements ? 3 : 0;
    if (part.images.length !== expected) problems.push(part.id + ' has an unexpected number of renders');
    for (const image of part.images) checkUrl(image.url);
    for (const id of part.blueprints) {
      if (!collection.blueprints.some(sheet => sheet.id === id)) problems.push(part.id + ' links to unknown drawing ' + id);
    }
  }
  for (const sheet of collection.blueprints) checkUrl(sheet.url);
  for (const item of collection.shared) for (const image of item.images) checkUrl(image.url);
}
for (const href of Object.values(catalog.brand)) checkUrl(href);
checkUrl('/');
checkUrl('/blueprints/');

const pages = htmlFiles(dist);
for (const file of pages) {
  const from = '/' + relative(dist, file).replaceAll('\\', '/').replace(/index\.html$/, '');
  const html = readFileSync(file, 'utf8');
  for (const [, href] of html.matchAll(/\b(?:href|src)="([^"]+)"/g)) {
    if (href.startsWith('#') || /^(data:|mailto:|tel:|javascript:)/.test(href)) continue;
    checkUrl(href, from);
  }
}
if (problems.length) {
  console.error([...new Set(problems)].join('\n'));
  process.exitCode = 1;
} else {
  console.log('Checked ' + pages.length + ' HTML pages, part routes, drawings and local asset links.');
}
