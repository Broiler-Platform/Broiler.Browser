"""Run the actual Browser release packager with fixture outputs and a local gh stub."""
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest
import zipfile

ROOT = Path(__file__).resolve().parents[1]
VERSION = '0.1.0-preview.999'
BASH = 'C:/Program Files/Git/bin/bash.exe' if os.name == 'nt' else shutil.which('bash')


@unittest.skipUnless(BASH and Path(BASH).exists(), 'Bash is required')
class ReleasePackagingTests(unittest.TestCase):
    def exercise(self, targets, draft=True, missing=False, label=''):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / 'eng').mkdir(parents=True)
            for name in ('release-draft.sh', 'write-component-manifest.py'):
                shutil.copy2(ROOT / 'eng' / name, root / 'eng' / name)
            subprocess.run(['git', 'init', '-q', str(root)], check=True)
            subprocess.run(['git', '-C', str(root), '-c', 'user.name=Test', '-c', 'user.email=test@example.invalid', 'commit', '--allow-empty', '-qm', 'fixture'], check=True)
            artifacts = root / 'artifacts'
            artifacts.mkdir()
            for target, rid, head in [('WINDOWS', 'win-x64', 'Windows'), ('LINUX', 'linux-x64', 'Linux')]:
                if target not in targets:
                    continue
                for variant in ('self-contained', 'framework-dependent'):
                    folder = artifacts / f'broiler-browser-{rid}-{variant}-{VERSION}'
                    folder.mkdir()
                    (folder / f'Broiler.Browser.{head}{".exe" if head == "Windows" else ""}').write_bytes(b'executable')
                    (folder / 'Browser.pdb').write_bytes(b'debug symbols')
            if 'ANDROID' in targets:
                folder = artifacts / f'broiler-browser-android-{VERSION}'
                folder.mkdir()
                for suffix in ('.aab', '-arm64.apk'):
                    (folder / f'Broiler.Browser-{VERSION}{suffix}').write_bytes(b'signed fixture')
            if missing:
                for path in artifacts.rglob('*.exe'):
                    path.unlink()
            stub = root / 'stub'
            stub.mkdir()
            (stub / 'gh').write_text('''#!/usr/bin/env bash
printf '%s\\n' "$@" > "$CAPTURE/args"
while [ "$#" -gt 0 ]; do
  if [ "$1" = --notes-file ]; then cp "$2" "$CAPTURE/notes"; fi
  case "$1" in *.json|*.txt|*.zip) if [ -f "$1" ]; then cp "$1" "$CAPTURE/"; fi ;; esac
  shift
done
''')
            (stub / 'gh').chmod(0o755)
            env = dict(os.environ, PATH=str(stub) + os.pathsep + os.environ['PATH'], CAPTURE=str(root),
                       CREATE_DRAFT=str(draft).lower(), RELEASE_LABEL=label)
            env.update({f'PUBLISH_{key}': str(key in targets).lower() for key in ('WINDOWS', 'LINUX', 'ANDROID')})
            result = subprocess.run([BASH, 'eng/release-draft.sh', VERSION, 'artifacts'], cwd=root, env=env, capture_output=True, text=True)
            if missing or not targets:
                self.assertNotEqual(result.returncode, 0)
                self.assertFalse((root / 'args').exists())
                return
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            args = (root / 'args').read_text()
            self.assertIn('--draft', args)
            notes = (root / 'notes').read_text()
            if label:
                self.assertIn(label, notes)
            for target, marker in [('WINDOWS', '-win-x64-'), ('LINUX', '-linux-x64-'), ('ANDROID', '-arm64.apk')]:
                self.assertEqual(marker in args, target in targets)
                self.assertEqual(marker in notes, target in targets)
            manifest = json.loads((root / 'component-release.json').read_text())
            self.assertEqual('browser-v' + VERSION, manifest['tag'])
            self.assertTrue((root / 'SHA256SUMS.txt').is_file())
            if 'WINDOWS' in targets:
                zip_path = root / f'Broiler.Browser-{VERSION}-win-x64-self-contained.zip'
                with zipfile.ZipFile(zip_path) as z:
                    self.assertEqual((2026, 1, 1, 0, 0, 0), z.getinfo('Broiler.Browser.Windows.exe').date_time)
                    self.assertNotIn('Browser.pdb', z.namelist())
                with zipfile.ZipFile(zip_path.with_name(zip_path.stem + '-symbols.zip')) as symbols:
                    self.assertEqual(symbols.read('Browser.pdb'), b'debug symbols')

    def test_each_target_alone(self):
        for target in ('WINDOWS', 'LINUX'):
            with self.subTest(target=target):
                self.exercise({target})

    def test_all_targets_published_with_bluebird_label(self):
        self.exercise({'WINDOWS', 'LINUX', 'ANDROID'}, draft=False, label='Bluebird - Preview 0')

    def test_missing_selected_output_fails_before_release(self):
        self.exercise({'WINDOWS'}, missing=True)

    def test_empty_selection_fails(self):
        self.exercise(set())


if __name__ == '__main__':
    unittest.main()
