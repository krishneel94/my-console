# File tools for the local AI, as two MCP servers Open WebUI connects to: "Files" (read, port 3001) and "Files (write)"
# (port 3002), both on 127.0.0.1 only. Every path is resolved (symlinks and junctions too) and must stay inside the
# roots in fs-roots.txt and outside the deny list below, whatever the roots say. Runs as the console user.
import fnmatch, functools, json, os, re, sys, time
from pathlib import Path

READ_MAX = 6000      # the model's memory is 8k tokens
WRITE_MAX = 1_000_000
DENY_PARTS = {'appdata', '.ssh', '.gnupg', '.git', '$recycle.bin', 'system volume information'}
DENY_DIRS = [r'C:\ProgramData\mc-stage', r'C:\ProgramData\padtest', r'C:\ProgramData\LocalLLM\webui', r'C:\Windows']
DENY_NAMES = ['*token*', '*secret*', '*password*', '*credential*', '*recovery*', '*.key', '*.pem', '*.pfx', '*.p12',
              '*.kdbx', 'id_rsa*', 'id_ed25519*', '.env', 'media.json', '*capture*.tgz', 'ntuser.dat*']
HIDE_KEYS = re.compile(r'pass|token|secret|key|link|cookie|session|auth', re.I)


def norm(p):
    return os.path.normcase(os.path.realpath(os.path.expandvars(str(p))))


def load_roots(lines):
    roots = []
    for line in lines:
        line = line.strip()
        if not line or line.startswith('#'): continue
        if line.startswith('*:'):   # that folder on every drive
            drives = [f'{d}:' for d in 'CDEFGHIJKLMNOPQRSTUVWXYZ' if os.path.isdir(f'{d}:\\')] if os.name == 'nt' else []
            roots += [d + line[2:] for d in drives if os.path.isdir(d + line[2:])]
        else:
            roots.append(os.path.expandvars(line))
    return [r for r in roots if os.path.isdir(r)]


class Guard:
    def __init__(self, roots, deny_dirs=DENY_DIRS):
        self.roots = [norm(r) for r in roots]
        self.deny = [norm(d) for d in deny_dirs]

    def check(self, path):
        raw = str(path)
        if not raw or raw.startswith(('\\\\', '//')) or '\0' in raw:
            raise PermissionError('network and device paths are not allowed')
        real = norm(raw)
        for p in (os.path.normcase(os.path.abspath(os.path.expandvars(raw))), real):
            root = next((r for r in self.roots if p == r or p.startswith(r.rstrip(os.sep) + os.sep)), None)
            if root is None:
                raise PermissionError(f'{raw} is outside the folders I can use: {", ".join(self.roots)}')
            parts = [s.lower() for s in re.split(r'[\\/]', p[len(root):]) if s]   # below the root
            if DENY_PARTS & set(parts) or any(p == d or p.startswith(d + os.sep) for d in self.deny):
                raise PermissionError(f'{raw} is private')
            if parts and any(fnmatch.fnmatch(parts[-1], n) for n in DENY_NAMES):
                raise PermissionError(f'{raw} may hold a secret, so it is off limits')
        return Path(os.path.realpath(os.path.expandvars(raw)))   # as written, for messages


def redact(text, name):
    if not name.lower().endswith('.json'): return text
    try: data = json.loads(text)
    except ValueError:   # not valid JSON: still hide "key": "value" pairs that look private
        return re.sub(r'("[^"]*(?:' + HIDE_KEYS.pattern + r')[^"]*"\s*:\s*)"(?:[^"\\]|\\.)+"', r'\1"[hidden]"', text, flags=re.I)
    def walk(o):
        if isinstance(o, dict): return {k: '[hidden]' if HIDE_KEYS.search(k) and isinstance(v, str) and v else walk(v) for k, v in o.items()}
        if isinstance(o, list): return [walk(v) for v in o]
        return o
    return json.dumps(walk(data), indent=2, ensure_ascii=False)


def read_text(p):
    with open(p, 'rb') as f: head = f.read(4096)
    if b'\0' in head: raise ValueError(f'{p} is a binary file ({p.stat().st_size} bytes)')
    return redact(p.read_text('utf-8-sig', errors='replace'), p.name)


def build(guard, write):
    from mcp.server.mcpserver import MCPServer
    from mcp.server.mcpserver.exceptions import ToolError
    roots = '; '.join(guard.roots)

    def tool(description):   # refusals and file errors reach the model as a message it can pass on
        def deco(f):
            @functools.wraps(f)
            def run(*a, **k):
                try: return f(*a, **k)
                except (OSError, ValueError) as e: raise ToolError(str(e)) from None
            return s.tool(description=description)(run)
        return deco
    if not write:
        s = MCPServer('Files', instructions=f'You can read files on this PC inside: {roots}. Use full Windows paths. '
                      'Some private files and secrets are off limits; say so if a tool refuses.')

        @tool('List a folder: each entry with type, size in bytes and modified date.')
        def list_dir(path: str) -> str:
            p = guard.check(path); out = []
            for e in sorted(p.iterdir(), key=lambda e: (not e.is_dir(), e.name.lower()))[:300]:
                try: guard.check(e)
                except PermissionError: continue
                st = e.stat()
                out.append(f'{"dir " if e.is_dir() else "file"}  {st.st_size:>12}  {time.strftime("%Y-%m-%d %H:%M", time.localtime(st.st_mtime))}  {e.name}')
            return '\n'.join(out) or '(empty)'

        @tool(f'Read a text file, up to {READ_MAX} characters at a time. offset picks where to start; '
                            'tail=true reads the end (for logs). Says how much is left.')
        def read_file(path: str, offset: int = 0, tail: bool = False) -> str:
            t = read_text(guard.check(path)); n = len(t)
            start = max(0, n - READ_MAX) if tail else max(0, offset)
            part = t[start:start + READ_MAX]
            return f'[characters {start}-{start + len(part)} of {n}]\n{part}'

        @tool('Find files by name pattern (like *.log or *sound*) under a folder, up to 100 results.')
        def search(folder: str, pattern: str) -> str:
            base = guard.check(folder); hits = []
            for dirpath, dirs, files in os.walk(base):
                dirs[:] = [d for d in dirs if _ok(guard, os.path.join(dirpath, d))]
                hits += [os.path.join(dirpath, f) for f in files if fnmatch.fnmatch(f.lower(), pattern.lower()) and _ok(guard, os.path.join(dirpath, f))]
                if len(hits) >= 100: break
            return '\n'.join(hits[:100]) or 'nothing found'

        @tool('Size, dates and type of a file or folder.')
        def file_info(path: str) -> str:
            p = guard.check(path); st = p.stat()
            return (f'{p}\n{"folder" if p.is_dir() else "file"}, {st.st_size} bytes\n'
                    f'modified {time.ctime(st.st_mtime)}, created {time.ctime(st.st_ctime)}')
    else:
        s = MCPServer('Files (write)', instructions=f'You can change files on this PC inside: {roots}. Before any '
                      'change, tell the user exactly which file you will change and how, and only go ahead once they agree.')

        def writable(path):
            p = guard.check(path)
            if p.is_file() and read_text(p) != p.read_text('utf-8-sig', errors='replace'):
                raise PermissionError(f'{path} holds hidden values, so I can only read it')
            return p

        @tool('Create or replace a text file. Replacing needs overwrite=true. Tell the user what you will write first.')
        def write_file(path: str, content: str, overwrite: bool = False) -> str:
            p = writable(path)
            if len(content) > WRITE_MAX: raise ValueError('too big')
            if p.exists() and not overwrite: raise FileExistsError(f'{p} exists; ask the user, then pass overwrite=true')
            p.write_text(content, 'utf-8'); return f'wrote {len(content)} characters to {p}'

        @tool('Add text to the end of a file (creates it if missing). Tell the user first.')
        def append_file(path: str, content: str) -> str:
            p = writable(path)
            with open(p, 'a', encoding='utf-8') as f: f.write(content)
            return f'added {len(content)} characters to {p}'

        @tool('Create a folder (and any missing parents).')
        def make_dir(path: str) -> str:
            p = guard.check(path); p.mkdir(parents=True, exist_ok=True); return f'made {p}'

        @tool('Move or rename a file or folder. Never replaces something already at the destination. Tell the user first.')
        def move(source: str, destination: str) -> str:
            a = guard.check(source); b = guard.check(destination)
            if b.exists(): raise FileExistsError(f'{b} already exists')
            a.rename(b); return f'moved {a} to {b}'
    return s


def _ok(guard, p):
    try: guard.check(p); return True
    except PermissionError: return False


def main():
    import asyncio, uvicorn
    here = Path(__file__).resolve().parent
    guard = Guard(load_roots((here / 'fs-roots.txt').read_text('utf-8-sig').splitlines()))
    servers = [uvicorn.Server(uvicorn.Config(build(guard, w).streamable_http_app(host='127.0.0.1'), host='127.0.0.1',
                                             port=port, log_level='warning')) for w, port in ((False, 3001), (True, 3002))]
    async def serve(): await asyncio.gather(*(s.serve() for s in servers))
    asyncio.run(serve())


if __name__ == '__main__':
    sys.exit(main())
