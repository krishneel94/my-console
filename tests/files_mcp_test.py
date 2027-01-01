# The local AI's file tools must stay inside their roots and away from secrets: python tests\files_mcp_test.py
import os, subprocess, sys, tempfile, unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'files' / 'llm'))
from files_mcp import Guard, redact


class GuardTests(unittest.TestCase):
    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp()).resolve()
        self.root = self.tmp / 'root'; self.out = self.tmp / 'outside'
        for d in (self.root / 'logs', self.root / 'AppData', self.root / 'stage', self.out): d.mkdir(parents=True)
        (self.root / 'logs' / 'setup.log').write_text('ok')
        (self.out / 'secret.txt').write_text('no')
        self.g = Guard([self.root], deny_dirs=[self.root / 'stage'])

    def denied(self, p):
        with self.assertRaises(PermissionError): self.g.check(p)

    def test_inside(self):
        self.assertEqual(self.g.check(self.root / 'logs' / 'setup.log').name, 'setup.log')
        self.g.check(self.root / 'logs' / 'new-file.txt')   # a file to create

    def test_outside_and_traversal(self):
        self.denied(self.out / 'secret.txt')
        self.denied(str(self.root / 'logs' / '..' / '..' / 'outside' / 'secret.txt'))
        self.denied(str(self.root) + 'x')   # a sibling whose name starts like the root
        self.denied('\\\\server\\share\\x.txt')
        self.denied('')

    def test_deny_list(self):
        self.denied(self.root / 'AppData' / 'x.txt')
        self.denied(self.root / 'stage' / 'a.ps1')
        for n in ('media.json', 'gh-token.txt', 'id_rsa', 'ente-recovery-key.txt', 'my.key', '.env'):
            self.denied(self.root / n)

    def test_link_escape(self):
        link = self.root / 'jump'
        if os.name == 'nt':
            subprocess.run(['cmd', '/c', 'mklink', '/J', str(link), str(self.out)], check=True, capture_output=True)
        else:
            link.symlink_to(self.out, target_is_directory=True)
        self.denied(link / 'secret.txt')

    def test_redact(self):
        t = redact('{"sleep": 30, "album_link": "https://x", "sunshine_password": "p", "nested": {"api_token": "t"}}', 'settings.json')
        self.assertNotIn('https://x', t); self.assertNotIn('"p"', t); self.assertIn('30', t); self.assertNotIn('"t"', t)
        self.assertEqual(redact('password=1', 'notes.txt'), 'password=1')
        self.assertNotIn('"p"', redact('{"sunshine_password": "p", oops', 'broken.json'))   # not valid JSON: still hidden

    def test_bom_json(self):
        from files_mcp import read_text
        f = self.root / 'settings.json'; f.write_bytes('\ufeff{"api_token": "t", "sleep": 30}'.encode('utf-8'))
        t = read_text(f); self.assertNotIn('"t"', t); self.assertIn('30', t)


if __name__ == '__main__':
    unittest.main()
