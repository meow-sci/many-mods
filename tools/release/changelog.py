#!/usr/bin/env python3
"""Per-mod changelogs from Conventional Commits.

A commit belongs to a mod's changelog when its scope names the mod (`feat(sky-fawkes): ...`) or it changes
a file under mods/<mod-id>/ outside docs/ and CHANGELOG.md. Only user-facing types are listed:
feat, fix, perf, revert, and anything marked breaking (`feat!:` or a `BREAKING CHANGE:` footer).
Everything else (docs, chore, ci, build, refactor, test, style) is left out unless breaking.

    changelog.py notes  --mod-id ID --version V [--tag-prefix PREFIX] [--to REF] [--channel main|beta] [--date YYYY-MM-DD]
        Markdown for one release: commits since the mod's previous release tag (for a stable release,
        the previous stable tag, so betas roll up into it). Printed to stdout.
    changelog.py update --mod-id ID --version V [--tag-prefix PREFIX] [--to REF] [--date YYYY-MM-DD]
        Prepend that section to mods/<id>/CHANGELOG.md (stable releases only).
    changelog.py check  <rev-range>
        Fail if any commit subject in the range is not a Conventional Commit.
"""
import argparse
import datetime
import os
from pathlib import Path
import re
import subprocess
import sys

ROOT = Path(os.environ.get('CHANGELOG_REPO') or Path(__file__).resolve().parents[2])
TYPES = ('feat', 'fix', 'perf', 'revert', 'refactor', 'docs', 'test', 'build', 'ci', 'chore', 'style')
SUBJECT = re.compile(r'^(?P<type>[a-z]+)(?:\((?P<scope>[a-z0-9][a-z0-9.,/-]*)\))?(?P<breaking>!)?: (?P<text>\S.*)$')
SECTIONS = (('breaking', 'Breaking changes'), ('feat', 'Features'), ('fix', 'Fixes'),
            ('perf', 'Performance'), ('revert', 'Reverts'))
SEPARATOR = '\x1e'
FIELD = '\x1f'
EXEMPT = (re.compile(r'^Merge '), re.compile(r'^Revert "'), re.compile(r'^(fixup|squash|amend)! '))


def git(*args):
    return subprocess.run(['git', '-C', str(ROOT), *args], check=True, capture_output=True, text=True).stdout


def parse(subject):
    match = SUBJECT.match(subject)
    if not match or match['type'] not in TYPES:
        return None
    return match


def previous_tag(mod_id, channel, before, tag_prefix=None):
    """The mod's release tag nearest to `before` in its history (excluding a tag on `before` itself).

    Stable notes look only at stable tags, so every beta since the previous stable rolls up into them;
    beta notes look at both. Beta tags on other branches are not ancestors and are never used.
    A custom prefix also recognizes the original mod-id prefix to preserve changelog history.
    """
    suffix = '' if channel == 'main' else '(-beta)?'
    prefixes = {f'{mod_id}-', tag_prefix or f'{mod_id}-'}
    pattern = re.compile(r'(?:' + '|'.join(re.escape(prefix) for prefix in prefixes) + r')[1-9][0-9]*\.[1-9][0-9]*\.0' + suffix)
    head = git('rev-parse', f'{before}^{{commit}}').strip()
    best = None
    for tag in git('tag', '--merged', before, '--list', *(f'{prefix}*' for prefix in prefixes)).split():
        if not pattern.fullmatch(tag) or git('rev-parse', f'{tag}^{{commit}}').strip() == head:
            continue
        distance = int(git('rev-list', '--count', f'{tag}..{before}').strip())
        if best is None or distance < best[0]:
            best = (distance, tag)
    return best[1] if best else None


def commits(mod_id, since, to):
    rev = f'{since}..{to}' if since else to
    out = git('log', '--no-merges', f'--format=%H{FIELD}%s{FIELD}%b{SEPARATOR}', rev)
    paths = set(git('log', '--no-merges', '--format=%H', rev, '--',
                    f'mods/{mod_id}/', f':(exclude)mods/{mod_id}/docs/', f':(exclude)mods/{mod_id}/CHANGELOG.md').split())
    result = []
    for record in out.split(SEPARATOR):
        record = record.strip('\n')
        if not record:
            continue
        sha, subject, body = (record.split(FIELD) + ['', ''])[:3]
        match = parse(subject)
        if not match:
            continue
        scopes = set((match['scope'] or '').split(','))
        if mod_id not in scopes and sha not in paths:
            continue
        breaking = bool(match['breaking']) or bool(re.search(r'^BREAKING[ -]CHANGE: ', body, re.M))
        kind = 'breaking' if breaking else match['type']
        if kind not in dict(SECTIONS):
            continue
        text = match['text']
        if match['scope'] and match['scope'] != mod_id:
            text = f"**{match['scope']}:** {text}"
        result.append((kind, f'{text} ({sha[:7]})'))
    return result


def compare_base():
    """https://github.com/<owner>/<repo> inside GitHub Actions (for compare links), else None."""
    server, repo = os.environ.get('GITHUB_SERVER_URL'), os.environ.get('GITHUB_REPOSITORY')
    return f'{server}/{repo}' if server and repo else None


def section(mod_id, version, since, to, date, tag_prefix=None):
    entries = commits(mod_id, since, to)
    lines = [f'## {version} ({date})', '']
    if since:
        base = compare_base()
        if base:
            tag = (tag_prefix or f'{mod_id}-') + version
            lines += [f'Changes since [`{since}`]({base}/compare/{since}...{tag}).', '']
        else:
            lines += [f'Changes since `{since}`.', '']
    else:
        lines += ['First release of this mod from the many-mods repository.', '']
    if not entries:
        lines += ['No user-facing changes; rebuilt from the current sources.', '']
    for kind, title in SECTIONS:
        items = [text for entry_kind, text in entries if entry_kind == kind]
        if items:
            lines += [f'### {title}', '', *[f'- {item}' for item in items], '']
    return '\n'.join(lines).rstrip() + '\n'


def update(mod_id, version, since, to, date, tag_prefix=None):
    path = ROOT / 'mods' / mod_id / 'CHANGELOG.md'
    header = f'# Changelog\n\nStable releases of `{mod_id}`, generated from Conventional Commits (see AGENTS.md).\n'
    existing = path.read_text() if path.exists() else header
    if f'\n## {version} (' in existing:
        return False
    body = (existing[len(header):] if existing.startswith(header) else existing).strip('\n')
    text = header + '\n' + section(mod_id, version, since, to, date, tag_prefix)
    if body:
        text += '\n' + body + '\n'
    path.write_text(text)
    return True


def check(rev_range):
    bad = []
    for line in git('log', '--no-merges', '--format=%h %s', rev_range).splitlines():
        sha, _, subject = line.partition(' ')
        if any(pattern.match(subject) for pattern in EXEMPT):
            continue
        if not parse(subject):
            bad.append(f'{sha} {subject}')
    if bad:
        print('Not Conventional Commits (type(scope): subject; see AGENTS.md):', file=sys.stderr)
        print('\n'.join(f'  {line}' for line in bad), file=sys.stderr)
        return 1
    return 0


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(dest='command', required=True)
    for name in ('notes', 'update'):
        command = sub.add_parser(name)
        command.add_argument('--mod-id', required=True)
        command.add_argument('--tag-prefix', help='Release tag prefix including trailing dash (defaults to mod-id followed by a dash)')
        command.add_argument('--version', required=True)
        command.add_argument('--to', default='HEAD')
        command.add_argument('--channel', choices=['main', 'beta'],
                             default='main' if name == 'update' else None)
        command.add_argument('--date', default=datetime.date.today().isoformat())
    sub.add_parser('check').add_argument('range')
    args = parser.parse_args()
    if args.command == 'check':
        return check(args.range)
    channel = args.channel or ('beta' if args.version.endswith('-beta') else 'main')
    since = previous_tag(args.mod_id, channel, args.to, args.tag_prefix)
    if args.command == 'notes':
        sys.stdout.write(section(args.mod_id, args.version, since, args.to, args.date, args.tag_prefix))
    else:
        print('updated' if update(args.mod_id, args.version, since, args.to, args.date, args.tag_prefix) else 'unchanged')
    return 0


if __name__ == '__main__':
    sys.exit(main())
