// node --test mod-listings/generate.test.ts
import assert from "node:assert/strict";
import { mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { test } from "node:test";
import { checkData, ICON_LIMITS, latestStable, listingRelease, newListingUrl, outsideLimits, renderLinks, renderToml, renderUnreleased, SCREENSHOT_LIMITS, toBbcode, webpSize, type Data, type Release } from "./generate.ts";

const data: Data = JSON.parse(readFileSync(join(import.meta.dirname, "mods.json"), "utf8"));
const mod = data.mods.find(({ id }) => id === "influenced")!;
const release: Release = { tag: "influenced-1.2.0", version: "1.2.0", date: "2026-12-01", url: "https://example.invalid", assets: [], gameVersion: "2026.12.7.6067" };
const image = { id: "screen1", url: "https://example.invalid/screen1.webp", sha256: "0".repeat(64), width: 1920, height: 1080, size: 1 };

test("mods.json matches the repository", () => assert.deepEqual(checkData(data), []));

test("checkData names each broken convention", () => {
  const broken = { ...mod, id: "purrTTY", mod_id: "purrTTY", name: "x", release_tag_prefix: "invalid prefix" };
  const errors = checkData({ ...data, mods: [...data.mods.filter(({ id }) => id !== "influenced"), broken] }).join("\n");
  assert.match(errors, /mods\/influenced is not in mods.json/);
  assert.match(errors, /purrTTY: the id is not lowercase kebab-case/);
  assert.match(errors, /purrTTY: release_tag_prefix must be/);
});

test("purrTTY's mod_id may differ from its folder, but must match its mod.toml and workflow", () => {
  const purrtty = data.mods.find(({ id }) => id === "purrtty")!;
  assert.equal(purrtty.mod_id, "purrTTY");
  const toml = renderToml(data, purrtty, release, null, []);
  assert.match(toml, /^id = "purrTTY"$/m);
  assert.match(toml, /^tag_prefix = "purrtty-"$/m);
  const links = renderLinks(data, purrtty, release, "new", null, []);
  assert.match(links, /filename=listings\/purrTTY\.toml/);
  assert.match(links, /\(purrTTY\/purrTTY\.toml\)/);
  assert.match(links, /\(purrTTY\/forum\.bbcode\)/);
  const errors = checkData({ ...data, mods: data.mods.map((each) => (each === purrtty ? { ...each, mod_id: "purrtty" } : each)) });
  assert.deepEqual(errors, [
    "purrtty: the workflow's mod-name, or its mod-id when it sets none, is not mod_id",
    "purrtty: the entry project's ModId is not mod_id",
    "purrtty: mod.toml name is not mod_id",
  ]);
});

test("One Way Works Spaceport uses its official friendly name", () => {
  const preGame = data.mods.find(({ id }) => id === "ooo-launch-complex")!;
  assert.equal(preGame.mod_id, "ooo-launch-complex");
  assert.equal(preGame.name, "One Way Works Spaceport");
  const toml = renderToml(data, preGame, release, null, []);
  assert.match(toml, /^id = "ooo-launch-complex"$/m);
  assert.match(toml, /^name = "One Way Works Spaceport"$/m);
  assert.match(toml, /^tag_prefix = "ooo-launch-complex-"$/m);
});

test("a friendly manifest name must match the explicitly configured display name", () => {
  const root = mkdtempSync(join(tmpdir(), "mod-listing-test-"));
  try {
    const listing = { ...data, mods: [mod] };
    const folder = join(root, "mods", mod.id);
    const workflows = join(root, ".github", "workflows");
    mkdirSync(folder, { recursive: true });
    mkdirSync(workflows, { recursive: true });
    const project = join(folder, "Entry.csproj");
    const manifest = join(folder, "mod.toml");
    writeFileSync(join(workflows, `${mod.id}.yml`), `  mod-id: ${mod.id}\n  title: ${mod.name}\n  project: mods/${mod.id}/Entry.csproj\n`);
    const setManifest = (name: string) => writeFileSync(manifest, `name = "${name}"\n[StarMap]\n`);
    const setProject = (extra = "") => writeFileSync(project, `<Project><PropertyGroup><ModId>${mod.mod_id}</ModId>${extra}</PropertyGroup></Project>`);

    setProject();
    setManifest(mod.mod_id);
    assert.deepEqual(checkData(listing, root), []);
    setManifest(mod.name);
    assert.deepEqual(checkData(listing, root), [`${mod.mod_id}: mod.toml name is not mod_id`]);

    setProject(`<ModDisplayName>${mod.name}</ModDisplayName>`);
    assert.deepEqual(checkData(listing, root), []);
    setManifest(mod.mod_id);
    assert.deepEqual(checkData(listing, root), [`${mod.mod_id}: mod.toml name is not the entry project's ModDisplayName`]);
    setManifest("Other Name");
    setProject("<ModDisplayName>Other Name</ModDisplayName>");
    assert.deepEqual(checkData(listing, root), [`${mod.mod_id}: name differs from the entry project's ModDisplayName`]);
  } finally {
    rmSync(root, { recursive: true, force: true });
  }
});

test("latestStable compares numbers and ignores betas, drafts and other mods", () => {
  const make = (tag_name: string, more = {}) => ({ tag_name, draft: false, prerelease: false, published_at: "", html_url: "", assets: [], ...more });
  const releases = [
    make("the-dish-1.9.0"), make("the-dish-1.14.0"), make("the-dish-1.15.0-beta", { prerelease: true }),
    make("the-dish-1.16.0", { draft: true }), make("the-dish-small-9.0.0"), make("blasto-2.0.0"),
  ];
  assert.equal(latestStable(releases, "the-dish-")?.tag_name, "the-dish-1.14.0");
  assert.equal(latestStable(releases, "influenced-"), null);
});

test("the rover pack has a disjoint release prefix and previews the listing until its first new release", () => {
  const rovers = data.mods.find(({ id }) => id === "ooo-rovers")!;
  const core = data.mods.find(({ id }) => id === "ooo-rovers-core")!;
  assert.equal(rovers.release_tag_prefix, "ooo-rovers-ooa-");
  assert.equal(core.release_tag_prefix, "ooo-rovers-core-");
  assert.match(renderToml(data, rovers, release, null, []), /^tag_prefix = "ooo-rovers-ooa-"$/m);
  const overlapping = { ...data, mods: data.mods.map((each) => each === rovers ? { ...each, release_tag_prefix: "ooo-rovers-" } : each) };
  assert.match(checkData(overlapping).join("\n"), /release_tag_prefix overlaps ooo-rovers-core/);
  assert.match(checkData(overlapping).join("\n"), /release_tag_prefix must match the workflow: "ooo-rovers-ooa-"/);

  const make = (tag_name: string, prerelease = false) => ({ tag_name, draft: false, prerelease, published_at: "", html_url: "", assets: [] });
  const legacy = make("ooo-rovers-1.20.0");
  const coreRelease = make("ooo-rovers-core-1.29.0");
  const beta = make("ooo-rovers-ooa-1.21.0-beta", true);
  const current = make("ooo-rovers-ooa-1.22.0");
  assert.deepEqual(listingRelease([legacy, coreRelease, beta], rovers), { found: legacy, prefix: "ooo-rovers-" });
  assert.deepEqual(listingRelease([legacy, coreRelease, beta, current], rovers), { found: current, prefix: "ooo-rovers-ooa-" });
  assert.deepEqual(listingRelease([legacy, coreRelease, current], core), { found: coreRelease, prefix: "ooo-rovers-core-" });
  assert.equal(listingRelease([coreRelease, beta], rovers), null);
});

test("toBbcode converts bullets and bold", () =>
  assert.equal(toBbcode(["a **b**", "", "- c", "- d"]), "a [B]b[/B]\n\n[LIST]\n[*]c\n[*]d\n[/LIST]"));

test("the rover core lists its install warning and shares the rover forum post", () => {
  const core = data.mods.find(({ id }) => id === "ooo-rovers-core")!;
  const rovers = data.mods.find(({ id }) => id === "ooo-rovers")!;
  assert.equal(core.forum_url, rovers.forum_url);
  assert.match(renderToml(data, core, release, image, []), /^description = """\n# DO NOT INSTALL DIRECTLY$/m);
  assert.equal(toBbcode(["# DO NOT INSTALL DIRECTLY", "", "**THIS IS NOT THE MOD YOU WANT!**"]),
    "[HEADING=1]DO NOT INSTALL DIRECTLY[/HEADING]\n\n[B]THIS IS NOT THE MOD YOU WANT![/B]");
  assert.match(renderLinks(data, core, release, "new", null, []), /shared post: \[forum\.bbcode\]\(ooo-rovers\/forum\.bbcode\)/);
  assert.equal(core.screenshot_count, 0);
});

test("the rover and spaceport listings declare required runtime and asset dependencies", () => {
  const rovers = data.mods.find(({ id }) => id === "ooo-rovers")!;
  const spaceport = data.mods.find(({ id }) => id === "ooo-launch-complex")!;
  assert.match(renderToml(data, rovers, release, null, []), /\[\[dependencies\]\]\nid = "ooo-rovers-core"\nkind = "required"/);
  const spaceportToml = renderToml(data, spaceport, release, null, []);
  assert.match(spaceportToml, /\[\[dependencies\]\]\nid = "ooo-rovers-core"\nkind = "required"/);
  assert.match(spaceportToml, /\[\[dependencies\]\]\nid = "ooo-rovers"\nkind = "required"/);
});

test("the prefilled link carries the whole file and fits in a Markdown link", () => {
  const toml = renderToml(data, mod, release, image, [image]);
  const url = newListingUrl(data.index_repository, mod.id, toml);
  assert.doesNotMatch(url, /[()\s]/);
  const query = new URL(url).searchParams;
  assert.equal(query.get("value"), toml);
  assert.equal(query.get("filename"), "listings/influenced.toml");
  assert.equal(query.get("message"), "List influenced");
});

test("renderLinks picks new, edit or nothing from the index", () => {
  assert.match(renderLinks(data, mod, release, "new", null, []), /\/new\/main\?/);
  assert.match(renderLinks(data, mod, release, "new", "old", []), /\/edit\/main\/listings\/influenced\.toml/);
  assert.match(renderLinks(data, mod, release, "new", "new", []), /no PR needed/);
});

test("a mod without a stable release is listed as waiting for one", () =>
  assert.match(renderUnreleased(mod), /## Influenced[^]*a first stable release, `influenced-X\.Y\.Z`/));

test("any image size within Borea's limits is accepted", () => {
  for (const [width, height] of [[1024, 1024], [410, 410], [256, 256], [512, 300], [2048, 1024]]) assert.equal(outsideLimits(ICON_LIMITS, width, height, 1), null);
  for (const [width, height] of [[255, 255], [1025, 1025], [1000, 400]]) assert.match(outsideLimits(ICON_LIMITS, width, height, 1)!, /shorter side/);
  for (const [width, height] of [[1920, 1080], [800, 600], [2048, 900]]) assert.equal(outsideLimits(SCREENSHOT_LIMITS, width, height, 1), null);
  assert.match(outsideLimits(SCREENSHOT_LIMITS, 2560, 1440, 1)!, /2048 pixels a side/);
  assert.match(outsideLimits(ICON_LIMITS, 512, 512, 256 * 1024 + 1)!, /bytes/);
});

test("webpSize reads a real screenshot", () =>
  assert.deepEqual(webpSize(readFileSync(join(import.meta.dirname, "../mods/influenced/docs/media/screen1.webp"))), { width: 1920, height: 1080 }));
