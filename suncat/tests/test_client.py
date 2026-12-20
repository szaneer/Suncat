"""@file
@brief Check experimental client assembly without downloading or building third-party code.
"""
from hashlib import sha256
from pathlib import Path
import json
import sys
import tempfile
import unittest
from unittest.mock import patch

SOURCE = Path(__file__).resolve().parents[1] / 'experiments'
sys.path.insert(0, str(SOURCE))
import apply  # noqa: E402
import flatpak  # noqa: E402


def fixture():
    """@brief Minimal manifest matching the fields used by the local generator."""
    modules = [{'name': name, 'sources': [{'type': 'git', 'commit': apply.REVISION}]}
               for name in flatpak.LICENSES]
    return {'app-id': flatpak.ORIGINAL, 'finish-args': ['--device=all', '--socket=wayland'], 'modules': modules}


class ClientTests(unittest.TestCase):
    """@brief Require pinned inputs, a separate identity and no test hooks in client sources."""

    def setUp(self):
        """@brief Use a fresh workspace owned by this test."""
        directory = tempfile.TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        self.root = Path(directory.name).resolve()

    def test_manifest_digest(self):
        """@brief Fail closed before parsing a changed upstream manifest."""
        path = self.root / 'fixture.json'
        binary = json.dumps(fixture()).encode()
        path.write_bytes(binary)
        with self.assertRaises(ValueError):
            flatpak.recipe(path)
        with patch.object(flatpak, 'SHA256', sha256(binary).hexdigest()):
            self.assertEqual(flatpak.recipe(path), fixture())
            path.write_bytes(binary + b' ')
            with self.assertRaises(ValueError):
                flatpak.recipe(path)

    def test_recipe(self):
        """@brief Check permitted resources, consent boundaries and licenses."""
        dest = self.root / 'recipe'
        manifest = flatpak.generate(dest, fixture())
        data = json.loads(manifest.read_text())
        self.assertEqual(data['app-id'], 'io.github.szaneer.SuncatLab')
        self.assertNotEqual(data['app-id'], flatpak.ORIGINAL)
        self.assertEqual(set(data['finish-args']),
                         {'--socket=wayland', '--device=input', '--device=dri', '--require-version=1.15.6'})
        for module in data['modules']:
            for license in flatpak.LICENSES[module['name']]:
                target = '/app/share/licenses/' + module['name'] + '/' + license
                self.assertTrue(any(target in script for script in module['post-install']))
        app = next(m for m in data['modules'] if m['name'] == 'moonlight')
        files = {s['path'] for s in app['sources'] if s['type'] in {'file', 'patch'}}
        self.assertEqual(files, {'suncat.metainfo.xml', 'suncat.svg', 'moonlight-6.2.patch', 'controller.hpp',
                                 'timing.hpp', 'budget.hpp', 'postprocess.hpp', 'late_view.hpp', 'shaders.hpp'})
        for name in files:
            self.assertTrue((dest / name).is_file())
            self.assertNotIn(b'controller_fixture', (dest / name).read_bytes())
            self.assertNotIn(b'SDL_JoystickAttachVirtualEx', (dest / name).read_bytes())
        self.assertEqual((dest / 'moonlight-6.2.patch').read_bytes(), apply.PATCH.read_bytes())
        for shader in ('upscale.glsl', 'late_view.glsl'):
            self.assertIn((SOURCE / shader).read_bytes(), (dest / 'shaders.hpp').read_bytes())
        with self.assertRaises(FileExistsError):
            flatpak.generate(dest, fixture())

    def test_wrong_project(self):
        """@brief Never modify the destination if the client version does not match."""
        dest = self.root / 'output'
        wrong_app = fixture()
        wrong_app['app-id'] = 'invalid'
        wrong_client = fixture()
        next(m for m in wrong_client['modules'] if m['name'] == 'moonlight')['sources'][0]['commit'] = 'other'
        for data in (wrong_app, wrong_client):
            with self.assertRaises(ValueError):
                flatpak.generate(dest, data)
            self.assertFalse(dest.exists())

    def test_apply_safety(self):
        """@brief Require the exact clean checkout and preserve existing files on refusal."""
        folder = self.root / 'app' / 'streaming'
        folder.mkdir(parents=True)
        with patch.object(apply.subprocess, 'check_output', side_effect=['unknown']):
            with self.assertRaises(ValueError):
                apply.apply(self.root)
        checks = [apply.REVISION, str(self.root)]
        with patch.object(apply.subprocess, 'check_output', side_effect=checks + [' M user-work']):
            with self.assertRaises(ValueError):
                apply.apply(self.root)
        where = folder / 'suncat'
        where.mkdir()
        marker = where / 'user-data'
        marker.write_text('unchanged')
        with patch.object(apply.subprocess, 'check_output', side_effect=checks + ['']):
            with self.assertRaises(ValueError):
                apply.apply(self.root)
        self.assertEqual(marker.read_text(), 'unchanged')

    def test_apply_rollback(self):
        """@brief If a final directory rename fails, undo only this patch in the temporary checkout."""
        folder = self.root / 'app' / 'streaming'
        folder.mkdir(parents=True)
        checks = [apply.REVISION, str(self.root), '', '', '', '']
        with patch.object(apply.subprocess, 'check_output', side_effect=checks) as git:
            with patch.object(Path, 'rename', side_effect=OSError('test')):
                with self.assertRaises(OSError):
                    apply.apply(self.root)
        self.assertIn('--check', git.call_args_list[3].args[0])
        self.assertIn('--reverse', git.call_args_list[-1].args[0])
        self.assertFalse(any(folder.iterdir()))


if __name__ == '__main__':
    unittest.main()
