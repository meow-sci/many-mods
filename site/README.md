# Meow Sci mod documentation

Static Astro site with Starlight for long-form documentation and custom product catalogs for browsing the native asset packs. The first collections are Out of Power Systems (electrics) and Out of Alignment Rovers.

## Develop

Requires Node.js 24, pnpm and Python 3. The static build requires no game installation or Blender.

```sh
pnpm install --frozen-lockfile
pnpm dev
pnpm build
pnpm check
pnpm preview
```

The dev and build commands prepare the catalog first. The built website is in `dist/` and can be hosted at the root of any static host. Set `SITE_URL` to the eventual site origin to supply canonical site URLs.

## Source content

- Part IDs, display names, native mass, connector definitions and subsystem specifications come from the packaged XML.
- Dimensions, families of reusable meshes and measured SVG drawings come from each mod's `art/` manifests and blueprints.
- Guides come from the existing mod README and documentation files. Local guide links are mapped to the site where available, and other source references link to the repository.
- Checked-in WebP previews are generated from authored Blender assemblies using the shared modeling showcase. Cart running gear is assembled from its shipped GLB and the native XML. The meshless hub motor has a specification page without a render.
- Branding uses the approved masters in `branding/meowsci/`.

The catalog generator is `scripts/prepare_catalog.py`. Generated JSON, Starlight Markdown and copied SVGs are ignored in Git and regenerated during the build.

## Refresh model previews

With Blender installed, run:

```sh
pnpm assets:render
pnpm assets:render --mod electrics --part LightPod --force
pnpm assets:render --mod rovers --force
```

The renderer calls `tools/modeling/showcase.py` with the KSA-style lighting profile. Each visible part gets three views; reusable components get a single view. It retains the compact WebP output under `public/parts/`, skipping previews already present unless `--force` is specified. Use `BLENDER` to provide a Blender executable path, and the optional `--device` and `--samples` to control rendering. The default is CPU and eight samples. Scratch Blender files and full-size intermediates are stored in `.render-cache/`.

After modifying a model, regenerate its canonical blueprint through its art pipeline, refresh the affected previews with `--force`, then build and check the site. The first build will fail if a required preview or measured sheet is missing. The `check` command verifies generated pages and internal asset links.

## Add another collection

Register the mod, native XML files, categories, featured parts, and source guides in the catalog generator. Add its art manifest to the renderer and its guide navigation to the Starlight configuration. The collection and part-page templates use the generated catalog automatically.
