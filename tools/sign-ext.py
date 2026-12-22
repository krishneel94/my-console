#!/usr/bin/env python3
"""Signs files/videolinks/ext with Mozilla (unlisted: not on the add-ons site, just signed) and writes
files/videolinks/video-links.xpi, which setup installs into Firefox by policy.
Bump "version" in the manifest first. Needs an addons.mozilla.org API key: AMO_KEY and AMO_SECRET in the environment
(https://addons.mozilla.org/developers/addon/api/key/)."""
import base64, hashlib, hmac, io, json, os, sys, time, urllib.request, uuid, zipfile

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
EXT = os.path.join(ROOT, 'files', 'videolinks', 'ext')
OUT = os.path.join(ROOT, 'files', 'videolinks', 'video-links.xpi')
API = 'https://addons.mozilla.org/api/v5/'


def token():
    b = lambda d: base64.urlsafe_b64encode(json.dumps(d).encode()).rstrip(b'=')
    now = int(time.time())
    msg = b({'alg': 'HS256', 'typ': 'JWT'}) + b'.' + b({'iss': os.environ['AMO_KEY'], 'jti': str(uuid.uuid4()), 'iat': now, 'exp': now + 60})
    sig = base64.urlsafe_b64encode(hmac.new(os.environ['AMO_SECRET'].encode(), msg, hashlib.sha256).digest()).rstrip(b'=')
    return 'JWT ' + (msg + b'.' + sig).decode()


def call(path, data=None, ctype='application/json', method=None):
    url = path if path.startswith('https://') else API + path
    q = urllib.request.Request(url, data=data, method=method, headers={'Authorization': token(), 'User-Agent': 'my-console'})
    if data is not None: q.add_header('Content-Type', ctype)
    with urllib.request.urlopen(q, timeout=60) as r:
        body = r.read()
    return body if not r.headers.get('Content-Type', '').startswith('application/json') else json.loads(body or b'{}')


def main():
    guid = json.load(open(os.path.join(EXT, 'manifest.json')))['browser_specific_settings']['gecko']['id']
    buf = io.BytesIO()
    with zipfile.ZipFile(buf, 'w', zipfile.ZIP_DEFLATED) as z:
        for f in sorted(os.listdir(EXT)): z.write(os.path.join(EXT, f), f)
    bound = uuid.uuid4().hex
    form = (f'--{bound}\r\nContent-Disposition: form-data; name="channel"\r\n\r\nunlisted\r\n'
            f'--{bound}\r\nContent-Disposition: form-data; name="upload"; filename="ext.zip"\r\nContent-Type: application/zip\r\n\r\n').encode() \
        + buf.getvalue() + f'\r\n--{bound}--\r\n'.encode()
    up = call('addons/upload/', form, f'multipart/form-data; boundary={bound}')
    for _ in range(60):
        if up.get('processed'): break
        time.sleep(5); up = call(f"addons/upload/{up['uuid']}/")
    if not up.get('valid'): sys.exit('rejected: ' + json.dumps(up.get('validation'), indent=1)[:4000])
    try:
        v = call(f'addons/addon/{guid}/versions/', json.dumps({'upload': up['uuid']}).encode())
    except urllib.error.HTTPError as e:
        if e.code != 404: raise
        v = call('addons/addon/', json.dumps({'version': {'upload': up['uuid']}}).encode())['version']   # first upload
    for _ in range(120):
        f = v.get('file') or {}
        if f.get('status') == 'public' and f.get('url'): break
        time.sleep(5); v = call(f"addons/addon/{guid}/versions/{v['id']}/")
    else: sys.exit('not signed yet; run again later')
    open(OUT, 'wb').write(call(f['url']))
    print(f"signed {guid} {v['version']} -> {os.path.relpath(OUT, ROOT)}")


if __name__ == '__main__':
    main()
