#!/usr/bin/env bash
# Builds the PlayStation-glyph NuvioDeck jar into files/build/ (git-ignored) for tasks/nuviodeck.yml.
#
#   ./build-nuviodeck-ps.sh                       # base jars from the [source] PC in inventory.ini
#   NUVIODECK_HOST=admin@192.168.1.80 ./build-nuviodeck-ps.sh
#   NUVIODECK_APP_DIR=/path/to/NuvioDeck/app ./build-nuviodeck-ps.sh   # a local copy of the app\ folder
#
# How: a "class patch", not a full Gradle build (that needs the Android SDK, iOS/native toolchains and
# release secrets). Only ControllerHintToolbar.kt changes (files/apps/nuviodeck-ps-glyphs.patch), so we
#   1. take the official v0.1.36 jars (from a PC with v0.1.36 installed; the original backup is used if
#      that PC already has the patched jar) and check the app jar's sha256,
#   2. compile the stock v0.1.36 ControllerHintToolbar.kt with kotlinc 2.4.10 + the Compose plugin
#      against those jars and require the result to be byte-identical to the shipped classes,
#   3. apply the patch, compile again, and swap only that file's classes into a copy of the shipped jar.
# Everything else in the jar (BuildConfig, keys, resources) stays exactly as released.
# Needs: git, curl, python3, ssh (or NUVIODECK_APP_DIR). Downloads kotlinc (~85 MB) and, without
# Java 17+ on JAVA_HOME/PATH, a Temurin JDK 21 (~200 MB) into files/build/nuviodeck-ps-work/.
set -euo pipefail
cd "$(dirname "$0")"
repo=$(pwd)

ND_TAG=v0.1.36
ND_COMMIT=a7531a603b7636a90028b63ec092a37078c9a2db
ND_JAR_SHA256=d49d3b7caf12b6e8e9b4b7c379800b30cc7032a06f1479a9729fbbe7ac1b81bb   # composeApp-desktop jar in the v0.1.36 MSI
KOTLIN_VERSION=2.4.10
KOTLIN_SHA256=473dd66c7a3ef4b182065b3da670466c1bf2773a9dbb0ed8b33a39fe9d4f876d
SRC_FILE=composeApp/src/commonMain/kotlin/com/nuvio/app/controller/ControllerHintToolbar.kt
PATCH=$repo/files/apps/nuviodeck-ps-glyphs.patch
UI_PATCH=$repo/files/apps/nuviodeck-ps-player-ui.patch   # the video player's overlay is HTML/JS: player-ui/controls.js
OUT_DIR=$repo/files/build
WORK=$OUT_DIR/nuviodeck-ps-work
mkdir -p "$WORK"

say() { echo "==> $*"; }
die() { echo "ERROR: $*" >&2; exit 1; }

# ---- Java 17+
java_ok() { [ -x "$1/bin/java" ] && "$1/bin/java" -version 2>&1 | grep -Eq 'version "(1[7-9]|[2-9][0-9])'; }
if [ -n "${JAVA_HOME:-}" ] && java_ok "$JAVA_HOME"; then :
elif command -v java >/dev/null && java_ok "$(dirname "$(dirname "$(readlink -f "$(command -v java)")")")"; then
  JAVA_HOME=$(dirname "$(dirname "$(readlink -f "$(command -v java)")")")
else
  JAVA_HOME=$WORK/jdk
  if ! java_ok "$JAVA_HOME"; then
    say "Downloading Temurin JDK 21"
    curl -fsSL -o "$WORK/jdk.tgz" "https://api.adoptium.net/v3/binary/latest/21/ga/linux/x64/jdk/hotspot/normal/eclipse"
    rm -rf "$JAVA_HOME"; mkdir -p "$JAVA_HOME"
    tar -xzf "$WORK/jdk.tgz" -C "$JAVA_HOME" --strip-components=1 && rm -f "$WORK/jdk.tgz"
  fi
fi
export JAVA_HOME

# ---- kotlinc (same Kotlin version as the release build; ships the Compose compiler plugin)
KOTLINC=$WORK/kotlinc
if [ ! -x "$KOTLINC/bin/kotlinc" ] || ! grep -q "$KOTLIN_VERSION" "$KOTLINC/build.txt" 2>/dev/null; then
  say "Downloading Kotlin $KOTLIN_VERSION compiler"
  curl -fsSL -o "$WORK/kotlinc.zip" "https://github.com/JetBrains/kotlin/releases/download/v$KOTLIN_VERSION/kotlin-compiler-$KOTLIN_VERSION.zip"
  echo "$KOTLIN_SHA256  $WORK/kotlinc.zip" | sha256sum -c --quiet || die "kotlinc checksum mismatch"
  rm -rf "$KOTLINC"
  (cd "$WORK" && "$JAVA_HOME/bin/jar" xf kotlinc.zip) && rm -f "$WORK/kotlinc.zip"
  chmod +x "$KOTLINC"/bin/*
fi

# ---- NuvioDeck source at the tag (sparse: just the file we patch + the Compose stability config)
SRC=$WORK/src
if [ ! -d "$SRC/.git" ]; then
  say "Fetching NuvioDeck $ND_TAG source"
  git clone -q --filter=blob:none --no-checkout --depth 1 --branch "$ND_TAG" https://github.com/kllakm/NuvioDeck.git "$SRC"
  git -C "$SRC" sparse-checkout set --no-cone "/$SRC_FILE" /composeApp/compose_stability_config.conf
fi
git -C "$SRC" checkout -q -f "$ND_TAG"
[ "$(git -C "$SRC" rev-parse HEAD)" = "$ND_COMMIT" ] || die "$ND_TAG does not point at $ND_COMMIT"

# ---- official v0.1.36 jars
BASE=$WORK/base-$ND_TAG
if [ -n "${NUVIODECK_APP_DIR:-}" ]; then
  rm -rf "$BASE"; mkdir -p "$BASE"; cp "$NUVIODECK_APP_DIR"/*.jar "$BASE"/
elif [ ! -f "$BASE/.complete" ]; then
  host=${NUVIODECK_HOST:-$(awk '/^\[source\]/{s=1;next} /^\[/{s=0} s && $1 !~ /^#/ && NF {
      for(i=2;i<=NF;i++){split($i,kv,"="); v[kv[1]]=kv[2]}; print v["ansible_user"] "@" v["ansible_host"]; exit}' inventory.ini 2>/dev/null)}
  [ -n "$host" ] || die "set NUVIODECK_HOST=user@pc (a PC with NuvioDeck $ND_TAG) or NUVIODECK_APP_DIR"
  say "Copying NuvioDeck $ND_TAG jars from $host"
  rm -rf "$BASE"; mkdir -p "$BASE"
  ssh -o BatchMode=yes "$host" 'cd /d "C:\Program Files\NuvioDeck\app" && tar -cf - *.jar' | tar -xf - -C "$BASE"
  # If that PC already runs the patched jar, use the untouched original it backed up.
  appjar=$(cd "$BASE" && ls composeApp-desktop-*.jar)
  if ! echo "$ND_JAR_SHA256  $BASE/$appjar" | sha256sum -c --quiet 2>/dev/null; then
    say "Installed $appjar is not the stock one; using the backup in nuviodeck-original"
    ssh -o BatchMode=yes "$host" "cd /d C:\\ProgramData\\ControllerSetup\\nuviodeck-original && tar -cf - $appjar" | tar -xf - -C "$BASE"
  fi
  touch "$BASE/.complete"
fi
appjar=$(cd "$BASE" && ls composeApp-desktop-*.jar) || die "no composeApp-desktop-*.jar in $BASE"
echo "$ND_JAR_SHA256  $BASE/$appjar" | sha256sum -c --quiet || die "$appjar is not the stock $ND_TAG jar (sha256 mismatch)"

# ---- compile helper. The release build uses module "Nuvio:composeApp", JVM 11, Compose source info,
# and Kotlin's own stdlib at compile time (the app ships a newer one only at run time).
compile() {   # $1 = output dir
  rm -rf "$1"
  local cp; cp=$(ls "$BASE"/*.jar | grep -v '/kotlin-stdlib-' | tr '\n' ':')
  "$KOTLINC/bin/kotlinc" -nowarn -jvm-target 11 -module-name Nuvio:composeApp -no-reflect \
    -cp "$cp" -Xfriend-paths="$BASE/$appjar" \
    -Xplugin="$KOTLINC/lib/compose-compiler-plugin.jar" \
    -P plugin:androidx.compose.compiler.plugins.kotlin:sourceInformation=true \
    -P "plugin:androidx.compose.compiler.plugins.kotlin:stabilityConfigurationPath=$SRC/composeApp/compose_stability_config.conf" \
    -d "$1" "$SRC/$SRC_FILE"
  rm -rf "$1/META-INF"
}

say "Compiling stock ControllerHintToolbar.kt (toolchain check)"
compile "$WORK/classes-stock"
python3 -I - "$BASE/$appjar" "$WORK/classes-stock" <<'EOF'
import os, sys, zipfile
jar, d = sys.argv[1], sys.argv[2]
z = zipfile.ZipFile(jar)
bad = []
for root, _, files in os.walk(d):
    for f in files:
        rel = os.path.relpath(os.path.join(root, f), d).replace(os.sep, '/')
        if open(os.path.join(root, f), 'rb').read() != z.read(rel):
            bad.append(rel)
if bad:
    sys.exit('toolchain check failed, rebuilt stock classes differ from the release: ' + ', '.join(bad))
print('    stock classes rebuilt byte-identical to the release')
EOF

say "Applying $(basename "$PATCH") and compiling"
git -C "$SRC" apply "$PATCH"
compile "$WORK/classes-ps"
git -C "$SRC" checkout -q -f "$ND_TAG"

say "Applying $(basename "$UI_PATCH") to the player overlay"
rm -rf "$WORK/ui" && mkdir -p "$WORK/ui/player-ui"
python3 -I -c 'import sys, zipfile; open(sys.argv[2], "wb").write(zipfile.ZipFile(sys.argv[1]).read("player-ui/controls.js"))' "$BASE/$appjar" "$WORK/ui/player-ui/controls.js"
(cd "$WORK/ui" && patch -s -p1 < "$UI_PATCH") || die "player overlay patch does not apply to $ND_TAG"

say "Patching the jar"
out=$OUT_DIR/$appjar
python3 -I - "$BASE/$appjar" "$WORK/classes-stock" "$WORK/classes-ps" "$out" "$WORK/ui/player-ui/controls.js" <<'EOF'
import os, sys, zipfile
src, stock, new, out, ui_js = sys.argv[1:6]
def classes(d):
    r = {}
    for root, _, files in os.walk(d):
        for f in files:
            p = os.path.join(root, f)
            r[os.path.relpath(p, d).replace(os.sep, '/')] = open(p, 'rb').read()
    return r
old, add = classes(stock), classes(new)   # old = every class the stock source file produced
zin = zipfile.ZipFile(src)
tmp = out + '.tmp'
with zipfile.ZipFile(tmp, 'w') as zout:
    for info in zin.infolist():
        if info.filename in old:
            continue
        data = open(ui_js, 'rb').read() if info.filename == 'player-ui/controls.js' else zin.read(info)
        zout.writestr(info, data, compress_type=info.compress_type)
    for name in sorted(add):
        zi = zipfile.ZipInfo(name, date_time=(1980, 2, 1, 0, 0, 0))
        zi.compress_type = zipfile.ZIP_DEFLATED
        zi.external_attr = 0o644 << 16
        zout.writestr(zi, add[name])
os.replace(tmp, out)
z = zipfile.ZipFile(out)
assert z.testzip() is None
n_src = sum(1 for n in zin.namelist() if n.endswith('.class'))
n_out = sum(1 for n in z.namelist() if n.endswith('.class'))
print(f'    removed {len(old)} classes, added {len(add)}: {n_src} -> {n_out} classes; player-ui/controls.js patched')
for name in sorted(add):
    print('     ', name)
EOF
sha256sum "$out" | awk '{print $1}' > "$out.sha256"
echo "$appjar" > "$OUT_DIR/nuviodeck-ps.jarname"
say "Done: $out ($(du -h "$out" | cut -f1), sha256 $(cat "$out.sha256"))"
