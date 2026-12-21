#!/usr/bin/env python3
"""Offline self-checks for the shared release tooling (no network, no GitHub writes).

    python3 tools/release/test_release_tools.py
"""
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest import mock
import zipfile

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent


def load(name):
    spec = importlib.util.spec_from_file_location(name.replace('-', '_'), HERE / f'{name}.py')
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


retention = load('release-retention')
stamp = load('stamp-release-version')
archive = load('check-release-archive')
stage_check = load('validate-stage')
changelog = load('changelog')


def release(number, tag, prerelease=False, draft=False, published='2026-12-01T00:00:00Z'):
    return dict(id=number, tag_name=tag, prerelease=prerelease, draft=draft, published_at=published)


class Metadata(unittest.TestCase):
    def run_meta(self, ref, event='push', run='42', major='2', mod_id='sky-fawkes', tag_prefix=None):
        with tempfile.TemporaryDirectory() as tmp:
            major_file = Path(tmp, 'release-major.txt')
            major_file.write_text(major + '\n')
            output = Path(tmp, 'out')
            output.write_text('')
            env = dict(os.environ, GITHUB_EVENT_NAME=event, GITHUB_REF=ref, GITHUB_RUN_NUMBER=run,
                       GITHUB_OUTPUT=str(output))
            command = ['bash', str(HERE / 'release-metadata.sh'), mod_id, 'Sky Fawkes', str(major_file)]
            if tag_prefix is not None:
                command.append(tag_prefix)
            result = subprocess.run(command, env=env, capture_output=True, text=True)
            values = dict(line.split('=', 1) for line in output.read_text().splitlines() if '=' in line)
            return result.returncode, values

    def test_main_is_stable_and_prefixed(self):
        code, values = self.run_meta('refs/heads/main')
        self.assertEqual(code, 0)
        self.assertEqual(values['tag'], 'sky-fawkes-2.42.0')
        self.assertEqual(values['version'], '2.42.0')
        self.assertEqual(values['prerelease'], 'false')
        self.assertEqual(values['channel'], 'main')
        self.assertEqual(values['title'], 'Sky Fawkes 2.42.0')

    def test_branch_is_beta(self):
        code, values = self.run_meta('refs/heads/feature/x')
        self.assertEqual((code, values['tag'], values['channel']), (0, 'sky-fawkes-2.42.0-beta', 'beta'))

    def test_custom_tag_prefix_changes_only_the_tag(self):
        for ref, suffix in [('refs/heads/main', ''), ('refs/heads/feature/x', '-beta')]:
            code, values = self.run_meta(ref, mod_id='ooo-rovers', tag_prefix='ooo-rovers-ooa-')
            self.assertEqual(code, 0)
            self.assertEqual(values['version'], '2.42.0' + suffix)
            self.assertEqual(values['tag'], 'ooo-rovers-ooa-2.42.0' + suffix)
        self.assertNotEqual(self.run_meta('refs/heads/main', tag_prefix='ooo-rovers-ooa')[0], 0)

    def test_pull_requests_and_tags_do_not_publish(self):
        self.assertEqual(self.run_meta('refs/pull/1/merge', event='pull_request')[1], {'publish': 'false'})
        self.assertEqual(self.run_meta('refs/tags/x')[1], {'publish': 'false'})

    def test_bad_major_fails(self):
        self.assertNotEqual(self.run_meta('refs/heads/main', major='0')[0], 0)


class Retention(unittest.TestCase):
    def test_keeps_newest_per_mod_and_ignores_other_mods(self):
        pages = [[release(i, f'sky-fawkes-2.{i}.0', published=f'2026-12-{i:02d}T00:00:00Z') for i in range(1, 6)]
                 + [release(50 + i, f'sky-fawkes-extra-2.{i}.0') for i in range(1, 4)]
                 + [release(90, 'blasto-2.1.0'), release(91, 'sky-fawkes-2.9.0', draft=True),
                    release(92, 'sky-fawkes-2.8.0-beta', prerelease=True), release(93, 'v1.11.0')]]
        self.assertEqual(retention.stale_tags(pages, 'sky-fawkes', 'main', 2),
                         ['sky-fawkes-2.3.0', 'sky-fawkes-2.2.0', 'sky-fawkes-2.1.0'])
        self.assertEqual(retention.stale_tags(pages, 'sky-fawkes', 'beta', 1), [])

    def test_beta_needs_prerelease_flag(self):
        pages = [[release(1, 'wing-walker-1.1.0-beta', prerelease=False),
                  release(2, 'wing-walker-1.2.0-beta', prerelease=True),
                  release(3, 'wing-walker-1.3.0-beta', prerelease=True)]]
        self.assertEqual(retention.stale_tags(pages, 'wing-walker', 'beta', 1), ['wing-walker-1.2.0-beta'])

    def test_renamed_prefix_retains_both_generations_and_ignores_core(self):
        pages = [[release(1, 'ooo-rovers-1.20.0'), release(2, 'ooo-rovers-ooa-1.21.0'),
                  release(3, 'ooo-rovers-core-1.20.0'), release(4, 'ooo-rovers-core-1.21.0'),
                  release(5, 'ooo-rovers-1.19.0-beta', prerelease=True),
                  release(6, 'ooo-rovers-ooa-1.22.0-beta', prerelease=True)]]
        self.assertEqual(retention.stale_tags(pages, 'ooo-rovers', 'main', 1, 'ooo-rovers-ooa-'),
                         ['ooo-rovers-1.20.0'])
        self.assertEqual(retention.stale_tags(pages, 'ooo-rovers', 'beta', 1, 'ooo-rovers-ooa-'),
                         ['ooo-rovers-1.19.0-beta'])
        self.assertEqual(retention.stale_tags(pages, 'ooo-rovers-core', 'main', 1),
                         ['ooo-rovers-core-1.20.0'])

    def test_rejects_bad_arguments(self):
        with self.assertRaises(ValueError):
            retention.stale_tags([], 'Bad Id', 'main', 1)
        with self.assertRaises(ValueError):
            retention.stale_tags([], 'ok', 'main', 0)


class Stamp(unittest.TestCase):
    def test_stamps_both_or_neither(self):
        with tempfile.TemporaryDirectory() as tmp:
            project, manifest = Path(tmp, 'M.csproj'), Path(tmp, 'mod.toml')
            project.write_text('<Project><PropertyGroup><Version>0.1.0</Version></PropertyGroup></Project>')
            manifest.write_text('name = "m"\nversion = "0.1.0"\n')
            stamp.stamp('2.7.0-beta', project, manifest)
            self.assertIn('<Version>2.7.0-beta</Version>', project.read_text())
            self.assertIn('version = "2.7.0-beta"', manifest.read_text())
            manifest.write_text('name = "m"\n')
            with self.assertRaises(ValueError):
                stamp.stamp('2.8.0', project, manifest)
            self.assertIn('<Version>2.7.0-beta</Version>', project.read_text())
            with self.assertRaises(ValueError):
                stamp.stamp('2.8.1', project, manifest)


class StageAndArchive(unittest.TestCase):
    def make(self, tmp, files):
        stage = Path(tmp, 'stage', 'demo-mod')
        stage.mkdir(parents=True)
        for name, data in files.items():
            Path(stage, name).parent.mkdir(parents=True, exist_ok=True)
            Path(stage, name).write_bytes(data)
        return stage

    def zip_of(self, tmp, stage, extra=None):
        path = Path(tmp, 'demo-mod-2.1.0.zip')
        with zipfile.ZipFile(path, 'w') as package:
            for file in stage.rglob('*'):
                if file.is_file():
                    package.write(file, 'demo-mod/' + file.relative_to(stage).as_posix())
            for name, data in (extra or {}).items():
                package.writestr(name, data)
        digest = hashlib.sha256(path.read_bytes()).hexdigest().upper()
        Path(str(path) + '.sha256').write_text(f'{digest}  {path.name}\n')
        return path

    def test_archive_matches_stage(self):
        with tempfile.TemporaryDirectory() as tmp:
            stage = self.make(tmp, {'a.dll': b'1', 'Assets/b.xml': b'2'})
            archive.check(stage, self.zip_of(tmp, stage))
            with self.assertRaises(ValueError):
                archive.check(stage, self.zip_of(tmp, stage, {'demo-mod/extra.txt': 'x'}))

    def test_stage_identity_and_host_exclusion(self):
        manifest = b'name = "demo-mod"\nversion = "2.1.0"\n\n[StarMap]\nEntryAssembly = "Demo"\n'
        with tempfile.TemporaryDirectory() as tmp:
            project = Path(tmp, 'Demo.csproj')
            project.write_text('<Project><PropertyGroup><ModId>demo-mod</ModId><Version>2.1.0</Version></PropertyGroup></Project>')
            source = Path(tmp, 'mod.toml')
            source.write_bytes(manifest)
            stage = self.make(tmp, {'Demo.dll': b'x', 'mod.toml': manifest,
                                    'Demo.deps.json': json.dumps({'libraries': {'Demo/2.1.0': {}}}).encode()})
            stage_check.check(stage, 'demo-mod', project, source)
            Path(stage, '0Harmony.dll').write_bytes(b'x')
            with self.assertRaises(ValueError):
                stage_check.check(stage, 'demo-mod', project, source)
            Path(stage, '0Harmony.dll').unlink()
            host = Path(tmp, 'host')
            host.mkdir()
            Path(host, 'BepuPhysics.dll').write_bytes(b'x')
            stage_check.check(stage, 'demo-mod', project, source, host)
            Path(stage, 'BepuPhysics.dll').write_bytes(b'x')
            with self.assertRaises(ValueError):
                stage_check.check(stage, 'demo-mod', project, source, host)
            Path(stage, 'BepuPhysics.dll').unlink()
            project.write_text('<Project><PropertyGroup><ModId>demo-mod</ModId><Version>2.2.0</Version></PropertyGroup></Project>')
            with self.assertRaises(ValueError):
                stage_check.check(stage, 'demo-mod', project, source)

    def test_stage_display_name_requires_explicit_project_opt_in(self):
        with tempfile.TemporaryDirectory() as tmp:
            project = Path(tmp, 'Demo.csproj')
            source = Path(tmp, 'mod.toml')
            stage = self.make(tmp, {'Demo.dll': b'x'})

            def set_project(display_name='', mod_id='demo-mod'):
                project.write_text(f'<Project><PropertyGroup><ModId>{mod_id}</ModId>'
                                   f'<Version>2.1.0</Version>{display_name}</PropertyGroup></Project>')

            def set_manifest(name):
                manifest = f'name = "{name}"\nversion = "2.1.0"\n\n[StarMap]\nEntryAssembly = "Demo"\n'
                source.write_text(manifest)
                Path(stage, 'mod.toml').write_text(manifest)

            set_project()
            set_manifest('demo-mod')
            stage_check.check(stage, 'demo-mod', project, source)
            set_manifest('Demo Mod')
            with self.assertRaisesRegex(ValueError, 'differs from ModDisplayName'):
                stage_check.check(stage, 'demo-mod', project, source)

            set_project('<ModDisplayName>Demo Mod</ModDisplayName>')
            stage_check.check(stage, 'demo-mod', project, source)
            for wrong in ('demo-mod', 'Demo mod'):
                set_manifest(wrong)
                with self.assertRaisesRegex(ValueError, 'differs from ModDisplayName'):
                    stage_check.check(stage, 'demo-mod', project, source)

            set_manifest('Demo Mod')
            set_project('<ModDisplayName>Demo Mod</ModDisplayName>', 'wrong-id')
            with self.assertRaisesRegex(ValueError, 'expected exactly one <ModId>'):
                stage_check.check(stage, 'demo-mod', project, source)

    def test_asset_only_stage(self):
        manifest = b'name = "demo-mod"\nversion = "2.1.0"\nassets = [ "Demo.xml", "Sub/More.xml" ]\n'
        with tempfile.TemporaryDirectory() as tmp:
            project = Path(tmp, 'Demo.csproj')
            project.write_text('<Project><PropertyGroup><ModId>demo-mod</ModId><Version>2.1.0</Version></PropertyGroup></Project>')
            source = Path(tmp, 'mod.toml')
            source.write_bytes(manifest)
            stage = self.make(tmp, {'mod.toml': manifest, 'Demo.xml': b'<Assets/>', 'Sub/More.xml': b'<Assets/>'})
            stage_check.check(stage, 'demo-mod', project, source)
            # A DLL nobody loads means a code mod that lost its [StarMap] table.
            Path(stage, 'Demo.dll').write_bytes(b'x')
            with self.assertRaises(ValueError):
                stage_check.check(stage, 'demo-mod', project, source)
            Path(stage, 'Demo.dll').unlink()
            # An asset the manifest names must ship.
            Path(stage, 'Sub/More.xml').unlink()
            with self.assertRaises(ValueError):
                stage_check.check(stage, 'demo-mod', project, source)
            # Neither code nor assets is not a mod; a [StarMap] table still needs its EntryAssembly.
            for broken in (b'name = "demo-mod"\nversion = "2.1.0"\n',
                           b'name = "demo-mod"\nversion = "2.1.0"\nassets = [ "Demo.xml" ]\n\n[StarMap]\n'):
                source.write_bytes(broken)
                Path(stage, 'mod.toml').write_bytes(broken)
                with self.assertRaises(ValueError):
                    stage_check.check(stage, 'demo-mod', project, source)

    def test_minimal_manifest_reader(self):
        """The reader used on Python < 3.11 sees the same keys tomllib does."""
        text = 'name = "demo-mod"\nassets = [ "A.xml", "B/C.xml" ]\n\n[StarMap]\nEntryAssembly = "Demo"\n'
        original, stage_check.tomllib = stage_check.tomllib, None
        try:
            self.assertEqual(stage_check.read_manifest(text), {
                'name': 'demo-mod', 'assets': ['A.xml', 'B/C.xml'], 'StarMap': {'EntryAssembly': 'Demo'}})
        finally:
            stage_check.tomllib = original



class ConventionalCommits(unittest.TestCase):
    def test_subjects(self):
        good = ['feat(sky-fawkes): add trail', 'fix: x', 'feat(purrtty,unscience)!: drop y', 'chore(repo): z',
                'build(deps): bump']
        bad = ['Add trail', 'feat:missing space', 'Feat(x): y', 'feature(x): y', 'feat(Sky): y', 'feat(x):  ']
        for subject in good:
            self.assertIsNotNone(changelog.parse(subject), subject)
        for subject in bad:
            self.assertIsNone(changelog.parse(subject), subject)



class ChangelogHistory(unittest.TestCase):
    """Notes are isolated per mod, and a stable release covers everything since the previous stable."""

    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.repo = Path(self.tmp.name)
        self.git('init', '-q', '-b', 'main')
        self.git('config', 'user.email', 'test@example.invalid')
        self.git('config', 'user.name', 'test')
        self.commit('mods/alpha/a.cs', 'chore: start')
        self.git('tag', 'alpha-2.1.0')
        os.environ['CHANGELOG_REPO'] = str(self.repo)

    def tearDown(self):
        os.environ.pop('CHANGELOG_REPO', None)
        self.tmp.cleanup()

    def git(self, *args):
        return subprocess.run(['git', '-C', str(self.repo), *args], check=True, capture_output=True, text=True).stdout

    def commit(self, path, message, body=''):
        file = self.repo / path
        file.parent.mkdir(parents=True, exist_ok=True)
        file.write_text(file.read_text() + 'x' if file.exists() else 'x')
        self.git('add', '-A')
        self.git('commit', '-q', '-m', message, *(['-m', body] if body else []))

    def notes(self, version, channel):
        changelog.ROOT = self.repo
        since = changelog.previous_tag('alpha', channel, 'HEAD')
        return since, changelog.section('alpha', version, since, 'HEAD', '2026-12-06')

    def test_isolation_and_stable_rollup(self):
        self.commit('mods/alpha/a.cs', 'feat(alpha): first feature')
        self.commit('mods/beta-mod/b.cs', 'feat(beta-mod): other mod feature')
        self.commit('mods/alpha/docs/x.md', 'docs(alpha): docs only')
        self.commit('build/x.props', 'build(repo): shared build change')
        self.git('tag', 'alpha-2.2.0-beta')
        self.commit('mods/alpha/a.cs', 'fix(alpha): second fix')
        self.commit('shared/S/s.cs', 'feat(alpha,beta-mod)!: shared api', 'BREAKING CHANGE: reinstall')
        since, beta = self.notes('2.3.0-beta', 'beta')
        self.assertEqual(since, 'alpha-2.2.0-beta')
        self.assertIn('second fix', beta)
        self.assertNotIn('first feature', beta)
        since, stable = self.notes('2.3.0', 'main')
        self.assertEqual(since, 'alpha-2.1.0')
        for text in ('first feature', 'second fix', 'shared api', '### Breaking changes', '### Features', '### Fixes'):
            self.assertIn(text, stable)
        for text in ('other mod feature', 'docs only', 'shared build change', 'start'):
            self.assertNotIn(text, stable)
        self.assertTrue(stable.startswith('## 2.3.0 (2026-12-06)'))
        with mock.patch.dict(os.environ, {'GITHUB_SERVER_URL': 'https://github.com', 'GITHUB_REPOSITORY': 'o/r'}):
            _, linked = self.notes('2.3.0', 'main')
        self.assertIn('Changes since [`alpha-2.1.0`](https://github.com/o/r/compare/alpha-2.1.0...alpha-2.3.0).', linked)

    def test_prefix_change_keeps_changelog_history_and_compare_links(self):
        changelog.ROOT = self.repo
        self.commit('mods/alpha/a.cs', 'feat(alpha): new feature')
        self.git('tag', 'alpha-core-2.2.0')
        self.commit('mods/alpha/a.cs', 'fix(alpha): newer fix')
        previous = changelog.previous_tag('alpha', 'main', 'HEAD', 'alpha-custom-')
        self.assertEqual(previous, 'alpha-2.1.0')
        with mock.patch.dict(os.environ, {'GITHUB_SERVER_URL': 'https://github.com', 'GITHUB_REPOSITORY': 'o/r'}):
            notes = changelog.section('alpha', '2.3.0', previous, 'HEAD', '2026-12-06', 'alpha-custom-')
        self.assertIn('https://github.com/o/r/compare/alpha-2.1.0...alpha-custom-2.3.0', notes)
        self.assertIn('new feature', notes)
        self.git('tag', 'alpha-custom-2.3.0')
        self.commit('mods/alpha/a.cs', 'fix(alpha): next fix')
        self.assertEqual(changelog.previous_tag('alpha', 'main', 'HEAD', 'alpha-custom-'), 'alpha-custom-2.3.0')


if __name__ == '__main__':
    unittest.main(verbosity=1)
