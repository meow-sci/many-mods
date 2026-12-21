import { defineConfig } from 'astro/config';
import { unified } from '@astrojs/markdown-remark';
import starlight from '@astrojs/starlight';

export default defineConfig({
  output: 'static',
  site: process.env.SITE_URL,
  markdown: { processor: unified() },
  integrations: [
    starlight({
      title: 'Meow Sci | Mod documentation',
      favicon: '/generated/brand/infinity-dark.svg',
      description: 'The official parts catalog and documentation for Meow Sci mods for Kitten Space Agency.',
      social: [{ icon: 'github', label: 'GitHub', href: 'https://github.com/meow-sci/many-mods' }],
      customCss: ['./src/styles/docs.css'],
      pagination: false,
      sidebar: [
        { label: 'Part catalog', items: [
          { label: 'Overview', link: '/' },
          { label: 'Electrics', link: '/electrics/' },
          { label: 'Rover parts', link: '/rovers/' },
          { label: 'Engineering drawings', link: '/blueprints/' },
        ] },
        { label: 'Out of Power Systems', items: [
          { label: 'Player guide', slug: 'docs/electrics/guide' },
          { label: 'Part reference', slug: 'docs/electrics/parts' },
          { label: 'Art and design', slug: 'docs/electrics/art' },
          { label: 'Package reference', slug: 'docs/electrics/overview' },
        ] },
        { label: 'Out of Alignment Rovers', items: [
          { label: 'Player guide', slug: 'docs/rovers/guide' },
          { label: 'Part reference', slug: 'docs/rovers/parts' },
          { label: 'Art and design', slug: 'docs/rovers/art' },
          { label: 'Make custom parts', slug: 'docs/rovers/making-parts' },
          { label: 'Package reference', slug: 'docs/rovers/overview' },
        ] },
      ],
    }),
  ],
});
