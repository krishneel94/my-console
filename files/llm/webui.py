# Starts Open WebUI on port 3000 with the settings in webui.env (KEY=VALUE lines) and the secret key in its data
# folder. LocalAI.exe runs it hidden; output goes to webui.log in the data folder.
import os, sys
from pathlib import Path

here = Path(__file__).resolve().parent
for line in (here / 'webui.env').read_text('utf-8-sig').splitlines():
    if '=' in line and not line.lstrip().startswith('#'):
        k, v = line.split('=', 1); os.environ[k.strip()] = v.strip()
data = Path(os.environ['DATA_DIR']); data.mkdir(parents=True, exist_ok=True)
if (here / 'primer.md').exists():   # the console primer as every chat's default system prompt (seeded on first start)
    import json
    os.environ['DEFAULT_MODEL_PARAMS'] = json.dumps({'system': (here / 'primer.md').read_text('utf-8'), 'function_calling': 'native'})
os.chdir(data)   # open-webui keeps .webui_secret_key in the working folder
log = data / 'webui.log'
if log.exists() and log.stat().st_size > 10_000_000: log.unlink()
sys.stdout = sys.stderr = open(log, 'a', encoding='utf-8', buffering=1)
sys.argv = ['open-webui', 'serve', '--host', '0.0.0.0', '--port', '3000']
from open_webui import app
app()
