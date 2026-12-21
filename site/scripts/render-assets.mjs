import { existsSync, mkdirSync, readFileSync } from 'node:fs';
import { resolve, dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { spawnSync } from 'node:child_process';
import sharp from 'sharp';

const site = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const repo = resolve(site, '..');
const cache = join(site, '.render-cache');
const blender = process.env.BLENDER || (process.platform === 'win32' && existsSync('C:/Program Files/Blender Foundation/Blender 5.3/blender.exe')
  ? 'C:/Program Files/Blender Foundation/Blender 5.3/blender.exe' : 'blender');
const args = process.argv.slice(2);
const option = (name, fallback) => args.includes(name) ? args[args.indexOf(name) + 1] : fallback;
const selectedMod = option('--mod', 'all');
const selectedPart = option('--part', null);
const device = option('--device', 'CPU');
const samples = option('--samples', '8');
const force = args.includes('--force');
const views = ['three-quarter', 'front', 'rear'];
const families = { electrics: 'ooo-electrics', rovers: 'ooo-rovers' };

if (selectedMod !== 'all' && !(selectedMod in families)) throw new Error(`Unknown collection: ${selectedMod}`);

function runBlender(script, ...parameters) {
  const result = spawnSync(blender, ['--background', '--factory-startup', '--python-exit-code', '1', '--python', script, '--', ...parameters], {
    cwd: repo, stdio: 'inherit', windowsHide: true,
  });
  if (result.error) throw result.error;
  if (result.status !== 0) throw new Error(`Blender failed (${result.status}): ${script}`);
}

function renderPath(collection, id, view) {
  return join(site, 'public', 'parts', collection, id, `${view}.webp`);
}

async function renderManifest(collection, manifestPath, entries, angles) {
  const selected = entries.filter(entry => (!selectedPart || entry.id === selectedPart) &&
    (force || angles.some(view => !existsSync(renderPath(collection, entry.id, view)))));
  if (!selected.length) return;
  const raw = join(cache, collection);
  mkdirSync(raw, { recursive: true });
  runBlender(join(repo, 'tools/modeling/showcase.py'), manifestPath, '--output', raw,
    '--parts', ...selected.map(entry => entry.id), '--views', ...angles,
    '--profiles', 'ksa', '--size', '840', '560', '--samples', samples, '--device', device, '--no-sheets');
  for (const entry of selected) {
    for (const view of angles) {
      const target = renderPath(collection, entry.id, view);
      mkdirSync(dirname(target), { recursive: true });
      await sharp(join(raw, `${entry.id}--ksa--${view}.png`)).webp({ quality: 85 }).toFile(target);
    }
  }
}

let matched = !selectedPart;
for (const [collection, mod] of Object.entries(families)) {
  if (selectedMod !== 'all' && selectedMod !== collection) continue;
  const art = join(repo, 'mods', mod, 'art');
  const manifestPath = join(art, 'showcase.json');
  const manifest = JSON.parse(readFileSync(manifestPath, 'utf8'));
  const definitions = JSON.parse(readFileSync(join(art, 'dims.json'), 'utf8')).parts;
  if (manifest.parts.some(entry => entry.id === selectedPart)) matched = true;
  await renderManifest(collection, manifestPath, manifest.parts.filter(entry => entry.id in definitions), views);
  await renderManifest(collection, manifestPath, manifest.parts.filter(entry => !(entry.id in definitions)), ['three-quarter']);

  // Cart gear is shipped as a native GLB plus XML, so assemble its existing final meshes only for preview.
  if (collection === 'rovers') {
    const ids = ['Cart_CornerFront', 'Cart_CornerRear', 'Cart_Wheel'];
    if (ids.includes(selectedPart)) matched = true;
    const needed = ids.filter(id => (!selectedPart || selectedPart === id) &&
      (force || views.some(view => !existsSync(renderPath(collection, id, view)))));
    if (needed.length) {
      const cart = join(cache, 'cart-gear');
      mkdirSync(cart, { recursive: true });
      runBlender(join(site, 'scripts/cart-previews.py'), repo, cart);
      const cartManifest = join(cart, 'showcase.json');
      const entries = JSON.parse(readFileSync(cartManifest, 'utf8')).parts;
      await renderManifest(collection, cartManifest, entries, views);
    }
  }
}
if (!matched) throw new Error(`No part named ${selectedPart} in the selected collection`);
