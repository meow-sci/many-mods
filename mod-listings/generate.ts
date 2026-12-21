// Writes every mod's Borea listing and forum post, and the links to submit them, from mods.json and the
// current state of the repository and its GitHub releases. Node 24 or later, no packages:
//
//   node mod-listings/generate.ts
//
// Set GH_TOKEN or GITHUB_TOKEN if GitHub's limit for calls without a token is used up. docs/mod-listings.md
// explains the data file, the media convention and how to submit a listing.
import { execFileSync } from "node:child_process";
import { createHash } from "node:crypto";
import { existsSync, readdirSync, readFileSync, mkdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";

export interface Mod {
  /** The folder under mods/ and the workflow: lowercase kebab-case. */
  id: string;
  /** The id the game, Borea and every generated file use: the installed folder and ZIP name. Only purrTTY's differs from `id`. */
  mod_id: string;
  name: string;
  /** A phrase that starts with A, An or The; the forum post says "<name> is <abstract>". */
  abstract: string;
  /** Lines of Markdown: headings, plain paragraphs, "- " bullets and **bold**, so that it also converts to BBCode. */
  description: string[];
  tags: string[];
  screenshot_count: number;
  forum_url: string | null;
  /** The mod whose generated post is used when both listings share a forum thread. */
  forum_post_id?: string;
  /** Required Borea mod IDs, including dependencies of asset-only packages. */
  required_dependencies?: string[];
  repository_url: string;
  issues_url: string;
  license: string;
  license_url: string;
  /** GitHub release tag prefix, including its trailing dash. */
  release_tag_prefix: string;
  spacedock_url: string | null;
  loader_id: string | null;
  loader_min: string | null;
}

export interface Data {
  repository: string;
  index_repository: string;
  authors: string[];
  mods: Mod[];
}

export interface Release {
  tag: string;
  version: string;
  /** YYYY-MM-DD */
  date: string;
  url: string;
  assets: string[];
  gameVersion: string;
}

export interface Image {
  id: string;
  url: string;
  sha256: string;
  width: number;
  height: number;
  size: number;
}

interface GitHubRelease {
  tag_name: string;
  draft: boolean;
  prerelease: boolean;
  published_at: string;
  html_url: string;
  assets: { name: string }[];
}

const ROOT = join(import.meta.dirname, "..");
const OUT = import.meta.dirname;
const KEBAB = /^[a-z0-9]+(-[a-z0-9]+)*$/;
// What content-index's tools/images.py accepts. `ratio`: the longer side may be that many times the shorter one, and
// only the shorter side has to be within `low` and `high`.
export const ICON_LIMITS = { low: 256, high: 1024, ratio: 2, bytes: 256 * 1024 };
export const SCREENSHOT_LIMITS = { low: 1, high: 2048, ratio: null, bytes: 1024 * 1024 };
type Limits = typeof ICON_LIMITS | typeof SCREENSHOT_LIMITS;
// GitHub answers 414 to a longer link.
const URL_LIMIT = 8000;

// --- Text formats -------------------------------------------------------------------------------------------------

const tomlString = (text: string): string => JSON.stringify(text);
const tomlArray = (items: string[]): string => `[${items.map(tomlString).join(", ")}]`;
const tomlMultiline = (text: string): string =>
  `"""\n${text.replaceAll("\\", "\\\\").replaceAll('"""', '""\\"')}"""`;

function imageTable(header: string, image: Image, withId: boolean): string {
  return [
    header,
    ...(withId ? [`id = ${tomlString(image.id)}`] : []),
    `url = ${tomlString(image.url)}`,
    `sha256 = ${tomlString(image.sha256)}`,
    `width = ${image.width}`,
    `height = ${image.height}`,
    `size = ${image.size}`,
  ].join("\n");
}

export function renderToml(data: Data, mod: Mod, release: Release, icon: Image | null, screenshots: Image[]): string {
  const description = [
    mod.description.join("\n"),
    ...(screenshots.length > 0 ? ["## Media", ...screenshots.map(({ id }) => `![${id}](ksa-image:${id})`)] : []),
  ].join("\n\n");
  const sections = [
    [
      "spec_version = 1",
      `id = ${tomlString(mod.mod_id)}`,
      'type = "mod"',
      `name = ${tomlString(mod.name)}`,
      `authors = ${tomlArray(data.authors)}`,
      `abstract = ${tomlString(mod.abstract)}`,
      `description = ${tomlMultiline(description)}`,
      `license = ${tomlString(mod.license)}`,
      `tags = ${tomlArray(mod.tags)}`,
    ].join("\n"),
    `[releases]\ngithub = ${tomlString(data.repository)}\ntag_prefix = ${tomlString(mod.release_tag_prefix)}`,
    [
      "[links]",
      ...(mod.forum_url ? [`forums = ${tomlString(mod.forum_url)}`] : []),
      `homepage = ${tomlString(mod.repository_url)}`,
      `repository = ${tomlString(mod.repository_url)}`,
      `bugtracker = ${tomlString(mod.issues_url)}`,
    ].join("\n"),
    `[compatibility]\ngame_min = ${tomlString(release.gameVersion)}`,
    ...(mod.loader_id && mod.loader_min
      ? [`[loader]\nid = ${tomlString(mod.loader_id)}\nmin = ${tomlString(mod.loader_min)}`]
      : []),
    ...(mod.required_dependencies ?? []).map((id) => `[[dependencies]]\nid = ${tomlString(id)}\nkind = "required"`),
    ...(icon ? [imageTable("[images.icon]", icon, false)] : []),
    ...screenshots.map((image) => imageTable("[[images.description]]", image, true)),
  ];
  return sections.join("\n\n") + "\n";
}

/** The Markdown that `description` allows, as BBCode. */
export function toBbcode(lines: string[]): string {
  const out: string[] = [];
  let inList = false;
  for (const line of lines) {
    const bullet = line.startsWith("- ");
    if (bullet !== inList) out.push(bullet ? "[LIST]" : "[/LIST]");
    inList = bullet;
    const heading = /^(#{1,6}) (.+)$/.exec(line);
    const content = heading ? `[HEADING=${heading[1].length}]${heading[2]}[/HEADING]` : bullet ? `[*]${line.slice(2)}` : line;
    out.push(content.replace(/\*\*(.+?)\*\*/g, "[B]$1[/B]"));
  }
  if (inList) out.push("[/LIST]");
  return out.join("\n");
}

export function renderForumPost(mod: Mod, release: Release, screenshots: Image[]): string {
  const spacedock = mod.spacedock_url ? `[URL]${mod.spacedock_url}[/URL]` : "n/a";
  return [
    [
      `[B]Updated for KSA version: [/B] v${release.gameVersion} (as of ${release.date})`,
      `[B]Source code: [/B][URL]${mod.repository_url}[/URL]`,
      `[B]Latest release: [/B][URL]${release.url}[/URL]`,
      `[B]SpaceDock: [/B] ${spacedock}`,
      `[B]Mod version: [/B] v${release.version}`,
      `[B]License:[/B] [URL='${mod.license_url}']${mod.license}[/URL]`,
    ].join("\n"),
    `${mod.name} is ${mod.abstract[0].toLowerCase()}${mod.abstract.slice(1)}.`,
    toBbcode(mod.description),
    ...(screenshots.length > 0 ? ["[B]Media[/B]", ...screenshots.map(({ url }) => `[IMG]${url}[/IMG]`)] : []),
  ].join("\n\n") + "\n";
}

/** Percent-encodes a query value: / : , stay as they are for a shorter link, and ( ) are encoded to fit a Markdown link. */
const queryValue = (text: string): string =>
  encodeURIComponent(text)
    .replace(/%(2F|3A|2C)/g, (escaped) => decodeURIComponent(escaped))
    .replaceAll("(", "%28")
    .replaceAll(")", "%29");

export function newListingUrl(indexRepository: string, id: string, toml: string | null): string {
  const query = [
    `filename=listings/${id}.toml`,
    `message=${queryValue(`List ${id}`)}`,
    `description=${queryValue(`Lists ${id}.`)}`,
    ...(toml === null ? [] : [`value=${queryValue(toml)}`]),
  ];
  return `https://github.com/${indexRepository}/new/main?${query.join("&")}`;
}

// --- Checks of mods.json ------------------------------------------------------------------------------------------

/** What is wrong with mods.json or with a mod's own ids; empty when the repository follows its conventions. */
export function checkData(data: Data, root: string = ROOT): string[] {
  const errors: string[] = [];
  const ids = data.mods.map(({ id }) => id);
  const folders = readdirSync(join(root, "mods")).filter((id) => existsSync(join(root, "mods", id, "mod.toml")));
  for (const id of folders) if (!ids.includes(id)) errors.push(`mods/${id} is not in mods.json`);
  if (new Set(ids).size !== ids.length) errors.push("mods.json lists an id twice");
  if (new Set(data.mods.map(({ mod_id }) => mod_id.toLowerCase())).size !== ids.length) errors.push("mods.json lists a mod_id twice");

  for (const mod of data.mods) {
    const fail = (message: string) => errors.push(`${mod.mod_id}: ${message}`);
    if (!KEBAB.test(mod.id)) fail("the id is not lowercase kebab-case");
    if (!mod.release_tag_prefix.endsWith("-") || !KEBAB.test(mod.release_tag_prefix.slice(0, -1))) fail("release_tag_prefix must be lowercase kebab-case followed by a dash");
    for (const other of data.mods) {
      if (other !== mod && other.release_tag_prefix.startsWith(mod.release_tag_prefix)) fail(`release_tag_prefix overlaps ${other.mod_id}'s prefix`);
    }
    if (!/^(A|An|The) .*[^.]$/.test(mod.abstract)) fail('abstract must start with "A", "An" or "The" and have no final period');
    if (/[`\[\]]/.test(mod.description.join("\n")) || mod.description.some((line) => line.startsWith("#") && !/^#{1,6} \S/.test(line))) fail("description may only use headings, paragraphs, - bullets and **bold**");
    if (!Number.isInteger(mod.screenshot_count) || mod.screenshot_count < 0) fail("screenshot_count must be 0 or more");
    if ((mod.loader_id === null) !== (mod.loader_min === null)) fail("set both loader_id and loader_min, or neither");
    if (mod.forum_post_id) {
      const post = data.mods.find(({ mod_id }) => mod_id === mod.forum_post_id);
      if (!post || post === mod || post.forum_post_id || !mod.forum_url || post.forum_url !== mod.forum_url) fail("forum_post_id must name another mod with the same forum_url and its own post");
    }
    const dependencies = mod.required_dependencies ?? [];
    if (new Set(dependencies).size !== dependencies.length) fail("required_dependencies contains duplicate IDs");
    for (const id of dependencies) {
      if (id === mod.mod_id || !data.mods.some(({ mod_id }) => mod_id === id)) fail(`required_dependencies names an unknown or self dependency: ${id}`);
    }
    if (!folders.includes(mod.id)) {
      fail(`mods/${mod.id}/mod.toml does not exist`);
      continue;
    }
    const manifest = readFileSync(join(root, "mods", mod.id, "mod.toml"), "utf8");
    if (/^\[StarMap\]/m.test(manifest) !== (mod.loader_id === "StarMap")) fail("loader_id does not match mod.toml's [StarMap] table");
    const workflow = readFileSync(join(root, ".github/workflows", `${mod.id}.yml`), "utf8");
    if (/^\s+mod-id:\s*(\S+)/m.exec(workflow)?.[1] !== mod.id) fail("the workflow's mod-id is not the id");
    const workflowPrefix = /^\s+release-tag-prefix:\s*(\S+)/m.exec(workflow)?.[1] ?? `${mod.id}-`;
    if (mod.release_tag_prefix !== workflowPrefix) fail(`release_tag_prefix must match the workflow: "${workflowPrefix}"`);
    if ((/^\s+mod-name:\s*(\S+)/m.exec(workflow)?.[1] ?? mod.id) !== mod.mod_id) fail("the workflow's mod-name, or its mod-id when it sets none, is not mod_id");
    if (/^\s+title:\s*(.+?)\s*$/m.exec(workflow)?.[1] !== mod.name) fail("name differs from the workflow's release title");
    const project = /^\s+project:\s*(\S+)/m.exec(workflow)?.[1];
    if (!project || !existsSync(join(root, project))) {
      fail("the workflow's entry project does not exist");
      continue;
    }
    const projectXml = readFileSync(join(root, project), "utf8");
    const projectIds = [...projectXml.matchAll(/<ModId>([^<]+)<\/ModId>/g)];
    if (projectIds.length !== 1 || projectIds[0][1] !== mod.mod_id) fail("the entry project's ModId is not mod_id");
    const displayNames = [...projectXml.matchAll(/<ModDisplayName>([^<]*)<\/ModDisplayName>/g)];
    if (displayNames.length > 1) fail("the entry project must declare at most one ModDisplayName");
    const displayName = displayNames[0]?.[1];
    const manifestName = /^name\s*=\s*"(.*)"/m.exec(manifest)?.[1];
    if (displayName) {
      if (manifestName !== displayName) fail("mod.toml name is not the entry project's ModDisplayName");
      if (mod.name !== displayName) fail("name differs from the entry project's ModDisplayName");
    } else if (manifestName !== mod.mod_id) {
      fail("mod.toml name is not mod_id");
    }
  }
  return errors;
}

// --- Releases -----------------------------------------------------------------------------------------------------

/** The newest stable release whose tag is exactly <prefix>X.Y.Z. */
export function latestStable(releases: GitHubRelease[], prefix: string): GitHubRelease | null {
  const numbers = (release: GitHubRelease) => release.tag_name.slice(prefix.length).split(".").map(Number);
  const stable = releases.filter(({ draft, prerelease, tag_name }) =>
    !draft && !prerelease && tag_name.startsWith(prefix) && /^\d+\.\d+\.\d+$/.test(tag_name.slice(prefix.length)));
  stable.sort((left, right) => {
    const [a, b] = [numbers(left), numbers(right)];
    return b[0] - a[0] || b[1] - a[1] || b[2] - a[2];
  });
  return stable[0] ?? null;
}

/** Use the previous prefix temporarily to render a preview while a renamed release is pending. */
export function listingRelease(releases: GitHubRelease[], mod: Mod): { found: GitHubRelease; prefix: string } | null {
  const current = latestStable(releases, mod.release_tag_prefix);
  if (current) return { found: current, prefix: mod.release_tag_prefix };
  const legacyPrefix = `${mod.id}-`;
  if (legacyPrefix === mod.release_tag_prefix) return null;
  const previous = latestStable(releases, legacyPrefix);
  return previous ? { found: previous, prefix: legacyPrefix } : null;
}

async function get(url: string): Promise<Response> {
  const token = process.env.GH_TOKEN || process.env.GITHUB_TOKEN;
  const headers: Record<string, string> = token && url.startsWith("https://api.github.com/") ? { authorization: `Bearer ${token}` } : {};
  const response = await fetch(url, { headers });
  if (!response.ok && response.status !== 404) throw new Error(`${url} answered ${response.status} ${response.statusText}`);
  return response;
}

async function getText(url: string): Promise<string> {
  const response = await get(url);
  if (response.status === 404) throw new Error(`${url} does not exist`);
  return response.text();
}

async function fetchReleases(repository: string): Promise<GitHubRelease[]> {
  const releases: GitHubRelease[] = [];
  for (let page = 1; ; page++) {
    const batch = JSON.parse(await getText(`https://api.github.com/repos/${repository}/releases?per_page=100&page=${page}`));
    releases.push(...batch);
    if (batch.length < 100) return releases;
  }
}

/** The KSA build a release was compiled against, from the pin in the repository at its tag. */
async function gameVersionAt(repository: string, tag: string): Promise<string> {
  const pin = await getText(`https://raw.githubusercontent.com/${repository}/${tag}/build/ksa-game-assemblies.env`);
  const version = /^KSA_GAME_VERSION=(\S+)$/m.exec(pin)?.[1];
  if (!version) throw new Error(`${tag} has no KSA_GAME_VERSION in build/ksa-game-assemblies.env`);
  return version;
}

// --- Media --------------------------------------------------------------------------------------------------------

const git = (...args: string[]): Buffer => execFileSync("git", args, { cwd: ROOT, maxBuffer: 64 * 1024 * 1024 });
const gitText = (...args: string[]): string => git(...args).toString().trim();

export function webpSize(bytes: Buffer): { width: number; height: number } {
  if (bytes.toString("latin1", 0, 4) !== "RIFF" || bytes.toString("latin1", 8, 12) !== "WEBP") throw new Error("not a WebP file");
  const chunk = bytes.toString("latin1", 12, 16);
  if (chunk === "VP8X") return { width: bytes.readUIntLE(24, 3) + 1, height: bytes.readUIntLE(27, 3) + 1 };
  if (chunk === "VP8 ") return { width: bytes.readUInt16LE(26) & 0x3fff, height: bytes.readUInt16LE(28) & 0x3fff };
  if (chunk === "VP8L") {
    const bits = bytes.readUInt32LE(21);
    return { width: (bits & 0x3fff) + 1, height: ((bits >>> 14) & 0x3fff) + 1 };
  }
  throw new Error(`unknown WebP chunk ${chunk}`);
}

/** Why Borea refuses an image of this size, or null. Any size within the limits is fine; none is required. */
export function outsideLimits(limits: Limits, width: number, height: number, bytes: number): string | null {
  const [shorter, longer] = [Math.min(width, height), Math.max(width, height)];
  if (bytes > limits.bytes) return `Borea takes at most ${limits.bytes} bytes`;
  if (limits.ratio === null) return shorter < limits.low || longer > limits.high ? `Borea takes ${limits.low} to ${limits.high} pixels a side` : null;
  return shorter < limits.low || shorter > limits.high || longer > limits.ratio * shorter
    ? `Borea takes a shorter side of ${limits.low} to ${limits.high} pixels and a longer side of at most ${limits.ratio} times that`
    : null;
}

/**
 * The record of a committed image. Its URL names the commit that last changed the file, so the bytes behind it
 * never change; a missing, uncommitted or too large file is added to `needs` instead.
 */
function readImage(repository: string, path: string, limits: Limits, needs: string[], commits: Set<string>): Image | null {
  const id = path.slice(path.lastIndexOf("/") + 1, -".webp".length);
  if (!existsSync(join(ROOT, path))) {
    needs.push(`\`${path}\` is missing`);
    return null;
  }
  if (gitText("status", "--porcelain", "--", path) !== "") {
    needs.push(`\`${path}\` is not committed`);
    return null;
  }
  const commit = gitText("log", "-1", "--format=%H", "--", path);
  const bytes = git("cat-file", "blob", `${commit}:${path}`);
  const { width, height } = webpSize(bytes);
  const outside = outsideLimits(limits, width, height, bytes.length);
  if (outside) {
    needs.push(`\`${path}\` is ${width}x${height}, ${bytes.length} bytes; ${outside}`);
    return null;
  }
  commits.add(commit);
  const sha256 = createHash("sha256").update(bytes).digest("hex");
  return { id, url: `https://raw.githubusercontent.com/${repository}/${commit}/${path}`, sha256, width, height, size: bytes.length };
}

// --- Output -------------------------------------------------------------------------------------------------------

/** The links.md section of one mod. `listed` is its listing on the index's main branch, or null. */
export function renderLinks(data: Data, mod: Mod, release: Release, toml: string, listed: string | null, needs: string[]): string {
  const lines = [`## ${mod.name}`, ""];
  const file = `[${mod.mod_id}.toml](${mod.mod_id}/${mod.mod_id}.toml)`;
  if (listed === toml) {
    lines.push("- **Borea:** listed and up to date, no PR needed");
  } else if (listed !== null) {
    const edit = `https://github.com/${data.index_repository}/edit/main/listings/${mod.mod_id}.toml`;
    lines.push(`- **Borea:** [open the PR that updates ${mod.mod_id}](${edit}), then replace the whole file with ${file}`);
  } else {
    const filled = newListingUrl(data.index_repository, mod.mod_id, toml);
    const empty = newListingUrl(data.index_repository, mod.mod_id, null);
    lines.push(filled.length <= URL_LIMIT
      ? `- **Borea:** [open the PR that lists ${mod.mod_id}](${filled}) (if GitHub refuses the long link: [empty file](${empty}), then paste ${file})`
      : `- **Borea:** [open the PR that lists ${mod.mod_id}](${empty}), then paste ${file}`);
  }
  lines.push(
    `- **Forum:** ${mod.forum_url ? `[thread](${mod.forum_url})` : "no thread yet"}, ${mod.forum_post_id ? "shared post" : "post"}: [forum.bbcode](${mod.forum_post_id ?? mod.mod_id}/forum.bbcode)`,
    `- **${release.tag.startsWith(mod.release_tag_prefix) ? "Stable release" : "Previous stable release"}:** [${release.tag}](${release.url})`,
  );
  if (needs.length > 0) lines.push("- **Still needed before the PR:**", ...needs.map((need) => `  - ${need}`));
  return lines.join("\n");
}

/** The links.md section of a mod whose version and KSA build are not known yet. */
export const renderUnreleased = (mod: Mod): string =>
  `## ${mod.name}\n\n- **Still needed before the PR:**\n  - a first stable release, \`${mod.release_tag_prefix}X.Y.Z\``;

async function main(): Promise<void> {
  const data: Data = JSON.parse(readFileSync(join(OUT, "mods.json"), "utf8"));
  const errors = checkData(data);
  if (errors.length > 0) throw new Error(`mods.json and the repository disagree:\n  ${errors.join("\n  ")}`);

  const releases = await fetchReleases(data.repository);
  const commits = new Set<string>();
  const files = new Map<string, string>();
  const sections: string[] = [];

  for (const mod of data.mods) {
    const selected = listingRelease(releases, mod);
    if (!selected) {
      sections.push(renderUnreleased(mod));
      console.log(`${mod.mod_id} has no stable release yet, skipped`);
      continue;
    }
    const { found, prefix } = selected;
    const release: Release = {
      tag: found.tag_name,
      version: found.tag_name.slice(prefix.length),
      date: found.published_at.slice(0, 10),
      url: found.html_url,
      assets: found.assets.map(({ name }) => name),
      gameVersion: await gameVersionAt(data.repository, found.tag_name),
    };

    const needs: string[] = [];
    if (prefix !== mod.release_tag_prefix) needs.push(`a first stable release with the new prefix, \`${mod.release_tag_prefix}X.Y.Z\`; rerun the generator after publishing it`);
    if (!mod.forum_url) needs.push("a forum thread: post `forum.bbcode`, then set `forum_url` in `mods.json`");
    if (!release.assets.includes(`${mod.mod_id}-${release.version}.zip`)) needs.push(`a stable release with \`${mod.mod_id}-X.Y.Z.zip\`: ${release.tag} has ${release.assets.filter((name) => name.endsWith(".zip")).join(", ")}`);
    const media = `mods/${mod.id}/docs/media`;
    const icon = readImage(data.repository, `${media}/borea_thumbnail.webp`, ICON_LIMITS, needs, commits);
    const screenshots = Array.from({ length: mod.screenshot_count }, (_, index) =>
      readImage(data.repository, `${media}/screen${index + 1}.webp`, SCREENSHOT_LIMITS, needs, commits)).filter((image) => image !== null);

    const toml = renderToml(data, mod, release, icon, screenshots);
    const listing = await get(`https://raw.githubusercontent.com/${data.index_repository}/main/listings/${mod.mod_id}.toml`);
    const listed = listing.status === 404 ? null : await listing.text();
    files.set(`${mod.mod_id}/${mod.mod_id}.toml`, toml);
    files.set(`${mod.mod_id}/forum.bbcode`, renderForumPost(mod, release, screenshots));
    sections.push(renderLinks(data, mod, release, toml, listed, needs));
    console.log(`${mod.mod_id} ${release.version}${needs.length > 0 ? `\n  - ${needs.join("\n  - ")}` : ""}`);
  }

  files.set("links.md", [
    "# Mod listing links",
    "Generated by `node mod-listings/generate.ts`; do not edit. [How listings work](../docs/mod-listings.md).",
    ...sections,
  ].join("\n\n") + "\n");
  for (const [path, text] of files) {
    mkdirSync(join(OUT, path, ".."), { recursive: true });
    writeFileSync(join(OUT, path), text);
  }

  const unmerged = [...commits].filter((commit) => gitText("branch", "-r", "--contains", commit, "--list", "origin/main") === "");
  if (unmerged.length > 0) {
    console.warn(`\nMedia from ${unmerged.length} commit(s) is not on origin/main yet. Merge it with a merge commit before opening a PR: the image links name those commits.`);
  }
}

if (import.meta.main) await main();
