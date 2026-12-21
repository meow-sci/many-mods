---
type: Repository Guide
title: Mod documentation website
description: How the Astro part catalogs use native XML, shared Blender renders, measured SVG blueprints and the existing mod documentation.
---

# Mod documentation website

The standalone [Astro site](../site/README.md) publishes browsable part catalogs and Starlight guides. Its first two collections use the electrics and rover asset packs. It does not participate in a mod's MSBuild or release distribution.

The static build reads the native asset XML, measured art manifests, blueprint SVGs and existing guides in the repository. WebP previews in `site/public/parts/` are produced by the shared Blender showcase using the KSA lighting profile and can be regenerated independently. When changing a model that appears on the site, update its previews and canonical drawings alongside the model.

Run `pnpm install --frozen-lockfile`, `pnpm build` and `pnpm check` from `site/` to verify the website. See [site/README.md](../site/README.md) for local preview, selective part rendering and adding catalogs.
