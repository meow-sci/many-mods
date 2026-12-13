# how to release mods on borea for ksa

1. need a forum post, example
  - example real one: https://forums.ahwoo.com/forums/kitten-space-agency/mod-releases/wobbly-windows.1566/
  - example bb code for the post markup: [forum-post-example.md](./forum-post-example.md)
2. need media
  - screenshots, resized to 1920 x 1080 converted to webp with following settings ideally:

    ```bash
    cwebp -resize 1920 1080 -q 95 screen1.png -o screen1.webp
    ```
  - borea thumbnail at 1024x1024 size also converted to webp like this ideally:

    ```bash
    cwebp -resize 1024 1024 -q 95 thumb.png -o thumb.webp
    ```
3. need a PR to the KSA Modding content-index
    - example real PR: https://github.com/KSAModding/content-index/pull/472
    - it's a single TOML file that fully describes the mod in a format that Borea understands
    - TOML example: [borea-listing-example.toml](./borea-listing-example.toml)
    - we must reference our media via a stable raw.githubusercontent.com URL
    - we must use a bespoke way in the markdown to reference the media like this `![screen1](ksa-image:screen1)` with the `ksa-image:` prefix
    - content we need to fill it out:
        - `spec_version = 1`
        - `id` (use kebab case like "sky-fawkes")
        - `type = "mod"`
        - `name` use Title Case like "Sky Fawkes" for human readability
        - `authors = ["Alex", "aka tomservo"]`
        - `abstract` short tagline description of the mod
        - `description` longer markdown multi-line fenced block using `"""` delimiter which is the main mod content description
        - `license = "MIT"`
        - `tags` string array of tags related to the mod behavior for example `tags = ["reentry", "vfx", "fire", "flames", "plasma"]`
        - `[releases]` section like this which uses a prefix string for selecting specific releases instead of all releases

          ```toml
          [releases]
          github = "meow-sci/many-mods"
          tag_prefix = "mod-prefix-"
          ```
        - `[links]` section like this

          ```toml
          [links]
          forums = "https://forums.ahwoo.com/forums/kitten-space-agency/mod-releases/sky-fawkes-release-reentry-vfx.1980/"
          homepage = "https://github.com/meow-sci/sky-fawkes"
          repository = "https://github.com/meow-sci/sky-fawkes"
          bugtracker = "https://github.com/meow-sci/sky-fawkes/issues"
          ```
        - `[compatibility]` section like this

          ```toml
          [compatibility]
          game_min = "2026.11.25.5949"
          ```
        - `[loader]` section like this

          ```toml
          [loader]
          id = "StarMap"
          min = "0.5.4"
          ```
        - `[images.icon]` section for the borea mod icon for example

          ```toml
          [images.icon]
          url = "https://raw.githubusercontent.com/meow-sci/sky-fawkes/459eac891e025afbeb59380165c0d3ebd721ba9d63e88b776858d5d039b06bd3/docs/media/thumb1.webp"
          sha256 = "4b8f118a293cb33ddefdb674c41021cb71ee6a9102472287a382322078308556"
          width = 1024
          height = 1024
          size = 110482
          ```

        - `[[images.description]]` and one of these sections per image used in the markdown description for example

          ```toml
          [[images.description]]
          id = "screen1"
          url = "https://raw.githubusercontent.com/meow-sci/sky-fawkes/f3caa3fbecbb4cc124405c5b488730e14eae4961ab57122ac81ebfbb08a830a1/docs/media/screen1.webp"
          sha256 = "4450b2416268961d2ba30d091ecd9dc4f2b7307811261cd02ab9eb0a9158df0a"
          width = 1920
          height = 1080
          size = 164070
          ```




# mod list

floaty-mcfloatface
influenced
purr2d2
purrTTY
sky-fawkes
spacecat-spiff
unscience
wing-walker
wobbly-windows

# Tested mod, collected and cataloged media

- [x] floaty-mcfloatface
- [ ] influenced
- [ ] purr2d2
- [ ] purrTTY
- [ ] sky-fawkes
- [ ] spacecat-spiff
- [ ] unscience
- [ ] wing-walker
- [x] wobbly-windows



# thumb checklist

- [ ] floaty-mcfloatface
- [ ] influenced
- [x] purr2d2
- [ ] purrTTY
- [x] sky-fawkes
- [ ] spacecat-spiff
- [x] unscience
- [ ] wing-walker
- [x] wobbly-windows

# docs/media + README changes checklist

- [ ] floaty-mcfloatface
- [ ] influenced
- [x] purr2d2
- [ ] purrTTY
- [x] sky-fawkes
- [ ] spacecat-spiff
- [x] unscience
- [ ] wing-walker
- [x] wobbly-windows

