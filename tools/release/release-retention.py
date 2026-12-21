#!/usr/bin/env python3
"""Select one mod's older rolling releases from all pages of the GitHub releases API.

    gh api --paginate --slurp repos/OWNER/REPO/releases?per_page=100 \
      | release-retention.py --mod-id sky-fawkes --channel main --keep 10

Only published, non-draft <tag-prefix>MAJOR.RUN.0[-beta] releases of that one mod, with the matching
prerelease flag, are candidates. Other mods' releases, named releases and drafts are never selected.
When a mod changes its prefix, releases under the original mod-id prefix share the same retention pool.
"""
import argparse
import json
import re
import sys


def matches(release, mod_id, channel, tag_prefix=None):
    suffix = '' if channel == 'main' else '-beta'
    prefixes = {f'{mod_id}-', tag_prefix or f'{mod_id}-'}
    pattern = r'(?:' + '|'.join(re.escape(prefix) for prefix in prefixes) + r')[1-9][0-9]*\.[1-9][0-9]*\.0' + re.escape(suffix)
    return (bool(release.get('prerelease')) == (channel == 'beta')
            and re.fullmatch(pattern, release['tag_name']) is not None)


def stale_tags(pages, mod_id, channel, keep, tag_prefix=None):
    if channel not in ('main', 'beta') or keep < 1:
        raise ValueError('Channel must be main or beta and retention must be positive')
    if not re.fullmatch(r'[a-z0-9]+(-[a-z0-9]+)*', mod_id):
        raise ValueError('Mod id must be lower-case kebab-case')
    if tag_prefix is not None and not re.fullmatch(r'[a-z0-9]+(-[a-z0-9]+)*-', tag_prefix):
        raise ValueError('Release tag prefix must be lower-case kebab-case followed by a dash')
    releases = [release for page in pages for release in page
                if not release.get('draft') and matches(release, mod_id, channel, tag_prefix)]
    releases.sort(key=lambda release: (release['published_at'], release['id']), reverse=True)
    return [release['tag_name'] for release in releases[keep:]]


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--mod-id', required=True)
    parser.add_argument('--tag-prefix', help='Release tag prefix including trailing dash (defaults to mod-id followed by a dash)')
    parser.add_argument('--channel', choices=['main', 'beta'], required=True)
    parser.add_argument('--keep', type=int, required=True)
    args = parser.parse_args()
    for tag in stale_tags(json.load(sys.stdin), args.mod_id, args.channel, args.keep, args.tag_prefix):
        print(tag)
