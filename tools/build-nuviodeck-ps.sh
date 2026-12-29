#!/usr/bin/env bash
# Rebuilds a class patch that files/nuviodeck/patch.ps1 swaps into NuvioDeck: files/nuviodeck/hintbar/ (PlayStation
# glyphs in the hint bar, ControllerHintToolbar.kt) or files/nuviodeck/hdrtitle/ ("HDR" in the window title for Smart
# HDR Manager, NativePlayerController.kt) or files/nuviodeck/focus/ (D-pad focus when a screen's remembered item is gone,
# ControllerFocusEngine.kt). Rerun when a NuvioDeck release changes that file; bump
# ND_TAG/ND_COMMIT/ND_JAR_SHA256/KOTLIN_* first.
# The codeine-* names build the same kind of patch for NuvioCodeineXO into files/codeine/ (files/codeine/patch.ps1):
# codeine-pad (player buttons, DesktopGamepadRemoteBridge.kt), codeine-hintbar (PlayStation glyphs) and codeine-typing
# (" - typing" on the window title while a text box takes typing, RemoteNavigation.kt, so ConsolePad opens its keyboard).
#
#   tools/build-nuviodeck-ps.sh [hintbar|hdrtitle|focus|codeine-pad|codeine-hintbar|codeine-typing]   # default hintbar; base jars from NUVIODECK_HOST
#   NUVIODECK_HOST=admin@192.168.1.80 ./build-nuviodeck-ps.sh
#   NUVIODECK_APP_DIR=/path/to/NuvioDeck/app ./build-nuviodeck-ps.sh   # a local copy of the app\ folder
#
# How: a "class patch", not a full Gradle build (that needs the Android SDK, iOS/native toolchains and
# release secrets). Only one source file changes (files/nuviodeck/<name>.patch), so we
#   1. take the official release jars (from a PC with that version installed; the original backup is used if
#      that PC already has the patched jar) and check the app jar's sha256,
#   2. compile the stock source file with kotlinc 2.4.10 + the Compose plugin
#      against those jars and require the result to be byte-identical to the shipped classes,
#   3. apply the patch, compile again, and swap only that file's classes into a copy of the shipped jar.
# Everything else in the jar (BuildConfig, keys, resources) stays exactly as released.
# Needs: git, curl, python3, ssh (or NUVIODECK_APP_DIR). Downloads kotlinc (~85 MB) and, without
# Java 17+ on JAVA_HOME/PATH, a Temurin JDK 21 (~200 MB) into files/build/nuviodeck-ps-work/.
set -euo pipefail
cd "$(dirname "$0")/.."
repo=$(pwd)

ND_TAG=v0.1.38
ND_COMMIT=9dde6142d160b043b1cb681715bd60eae0fe45db
ND_JAR_SHA256=84f78828a6240f8dd3e0f04a32d67e869f277e4343a2fa579b9bf1c01978a05b   # composeApp-desktop jar in the v0.1.38 MSI
KOTLIN_VERSION=2.4.10
KOTLIN_SHA256=473dd66c7a3ef4b182065b3da670466c1bf2773a9dbb0ed8b33a39fe9d4f876d
NAME=${1:-hintbar}
APP=nuviodeck; GIT_URL=https://github.com/kllakm/NuvioDeck.git
APP_DIR_WIN='C:\Program Files\NuvioDeck\app'; ORIGINAL_WIN='C:\ProgramData\ControllerSetup\nuviodeck-original'
if [ "${NAME#codeine-}" != "$NAME" ]; then
  APP=codeine; GIT_URL=https://github.com/codeineXO/NuvioCodeineXO.git
  ND_TAG=v6.2.3
  ND_COMMIT=0e78f2c55c9391d5830f56792c428d9a8c2e0737
  ND_JAR_SHA256=6d2a7b274fa6e0cc9d8d0e552d21e855db617aa7d7a470db82b13d62ff0e2c1c   # composeApp-desktop jar in the v6.2.3 installer
  APP_DIR_WIN='%LOCALAPPDATA%\Programs\NuvioCodeineXO\app'; ORIGINAL_WIN='C:\ProgramData\CodeinePatch\backup'
fi
case $NAME in
  hintbar)  SRC_FILE=composeApp/src/commonMain/kotlin/com/nuvio/app/controller/ControllerHintToolbar.kt ;;
  hdrtitle) SRC_FILE=composeApp/src/desktopMain/kotlin/com/nuvio/app/features/player/desktop/NativePlayerController.kt ;;
  focus)    SRC_FILE=composeApp/src/commonMain/kotlin/com/nuvio/app/controller/ControllerFocusEngine.kt ;;
  codeine-pad)     SRC_FILE=composeApp/src/desktopMain/kotlin/com/nuvio/app/controller/DesktopGamepadRemoteBridge.kt ;;
  codeine-hintbar) SRC_FILE=composeApp/src/commonMain/kotlin/com/nuvio/app/controller/ControllerHintToolbar.kt ;;
  codeine-typing)  SRC_FILE=composeApp/src/commonMain/kotlin/com/nuvio/app/core/ui/RemoteNavigation.kt ;;
  *) echo "usage: $0 [hintbar|hdrtitle|focus|codeine-pad|codeine-hintbar|codeine-typing]" >&2; exit 1 ;;
esac
OUT_NAME=${NAME#codeine-}
PATCH=$repo/files/$APP/$OUT_NAME.patch
OUT_DIR=$repo/files/build
WORK=$OUT_DIR/$APP-ps-work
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
  say "Fetching $APP $ND_TAG source"
  git clone -q --filter=blob:none --no-checkout --depth 1 --branch "$ND_TAG" "$GIT_URL" "$SRC"
fi
git -C "$SRC" sparse-checkout set --no-cone "/$SRC_FILE" /composeApp/compose_stability_config.conf
git -C "$SRC" checkout -q -f "$ND_TAG"
[ "$(git -C "$SRC" rev-parse HEAD)" = "$ND_COMMIT" ] || die "$ND_TAG does not point at $ND_COMMIT"

# ---- official release jars
BASE=$WORK/base-$ND_TAG
if [ -n "${NUVIODECK_APP_DIR:-}" ]; then
  rm -rf "$BASE"; mkdir -p "$BASE"; cp "$NUVIODECK_APP_DIR"/*.jar "$BASE"/
elif [ ! -f "$BASE/.complete" ]; then
  host=${NUVIODECK_HOST:-$(awk '/^\[source\]/{s=1;next} /^\[/{s=0} s && $1 !~ /^#/ && NF {
      for(i=2;i<=NF;i++){split($i,kv,"="); v[kv[1]]=kv[2]}; print v["ansible_user"] "@" v["ansible_host"]; exit}' inventory.ini 2>/dev/null)}
  [ -n "$host" ] || die "set NUVIODECK_HOST=user@pc (a PC with NuvioDeck $ND_TAG) or NUVIODECK_APP_DIR"
  say "Copying NuvioDeck $ND_TAG jars from $host"
  rm -rf "$BASE"; mkdir -p "$BASE"
  ssh -o BatchMode=yes "$host" "cd /d \"$APP_DIR_WIN\" && tar -cf - *.jar" | tar -xf - -C "$BASE"
  # If that PC already runs the patched jar, use the untouched original it backed up.
  appjar=$(cd "$BASE" && ls composeApp-desktop-*.jar)
  if ! echo "$ND_JAR_SHA256  $BASE/$appjar" | sha256sum -c --quiet 2>/dev/null; then
    say "Installed $appjar is not the stock one; using the backup in $ORIGINAL_WIN"
    ssh -o BatchMode=yes "$host" "cd /d $ORIGINAL_WIN && tar -cf - $appjar" | tar -xf - -C "$BASE"
  fi
  touch "$BASE/.complete"
fi
appjar=$(cd "$BASE" && ls composeApp-desktop-*.jar) || die "no composeApp-desktop-*.jar in $BASE"
echo "$ND_JAR_SHA256  $BASE/$appjar" | sha256sum -c --quiet || die "$appjar is not the stock $ND_TAG jar (sha256 mismatch)"

# ---- compile helper. The release build uses module "Nuvio:composeApp", JVM 11, Compose source info, kotlinx.serialization,
# and Kotlin's own stdlib at compile time (the app ships a newer one only at run time).
compile() {   # $1 = output dir
  rm -rf "$1"
  local cp; cp=$(ls "$BASE"/*.jar | grep -v '/kotlin-stdlib-' | tr '\n' ':')
  "$KOTLINC/bin/kotlinc" -nowarn -jvm-target 11 -module-name Nuvio:composeApp -no-reflect \
    -cp "$cp" -Xfriend-paths="$BASE/$appjar" \
    -Xplugin="$KOTLINC/lib/compose-compiler-plugin.jar" \
    -Xplugin="$KOTLINC/lib/kotlinx-serialization-compiler-plugin.jar" \
    -P plugin:androidx.compose.compiler.plugins.kotlin:sourceInformation=true \
    -P "plugin:androidx.compose.compiler.plugins.kotlin:stabilityConfigurationPath=$SRC/composeApp/compose_stability_config.conf" \
    -d "$1" "$SRC/$SRC_FILE"
  rm -rf "$1/META-INF"
}

say "Compiling stock $(basename "$SRC_FILE") (toolchain check)"
compile "$WORK/classes-stock"
# Byte-identical, or, when compiled apart from the rest of the app, the same members and bytecode in another order
# (Kotlin can emit interface default-method stubs in a different order then).
python3 -I - "$BASE/$appjar" "$WORK/classes-stock" "$JAVA_HOME/bin/javap" <<'EOF'
import os, re, subprocess, sys, tempfile, zipfile
jar, d, javap = sys.argv[1:4]
z = zipfile.ZipFile(jar)
def members(path):
    out = subprocess.run([javap, '-c', '-p', path], capture_output=True, text=True, check=True).stdout
    # the release was compiled against an older kotlinx-coroutines; both calls exist in the one it ships
    out = out.replace('Method kotlinx/coroutines/Job$DefaultImpls.cancel$default', 'InterfaceMethod kotlinx/coroutines/Job.cancel$default')
    return sorted(re.sub(r'#\d+', '#', out).split('\n\n'))
bad, reordered = [], []
for root, _, files in os.walk(d):
    for f in files:
        p = os.path.join(root, f); rel = os.path.relpath(p, d).replace(os.sep, '/')
        rb = z.read(rel)
        if open(p, 'rb').read() == rb: continue
        with tempfile.NamedTemporaryFile(suffix='.class', delete=False) as t: t.write(rb)
        (reordered if members(p) == members(t.name) else bad).append(rel); os.unlink(t.name)
if bad:
    sys.exit('toolchain check failed, rebuilt stock classes differ from the release: ' + ', '.join(bad))
print('    stock classes match the release' + (f' ({len(reordered)} with members in another order)' if reordered else ''))
EOF

say "Applying $(basename "$PATCH") and compiling"
git -C "$SRC" apply "$PATCH"
compile "$WORK/classes-ps"
git -C "$SRC" checkout -q -f "$ND_TAG"

say "Writing files/$APP/$OUT_NAME"
python3 -I - "$WORK/classes-stock" "$WORK/classes-ps" "$repo/files/$APP" "$OUT_NAME" "$BASE/$appjar" <<'EOF'
import hashlib, os, shutil, sys, zipfile
stock, new, dest, name, jar = sys.argv[1:6]
z = zipfile.ZipFile(jar)
def walk(d):
    for root, _, files in os.walk(d):
        for f in files:
            p = os.path.join(root, f)
            yield os.path.relpath(p, d).replace(os.sep, '/'), p
shutil.rmtree(os.path.join(dest, name), ignore_errors=True)
for rel, p in walk(new):
    out = os.path.join(dest, name, rel); os.makedirs(os.path.dirname(out), exist_ok=True); shutil.copyfile(p, out)
lines = sorted(f"{hashlib.sha256(z.read(rel)).hexdigest()} {rel}" for rel, _ in walk(stock))   # the release's own bytes
open(os.path.join(dest, name + '-stock.sha256'), 'w').write('\n'.join(lines) + '\n')
print(f'    {len(lines)} stock classes fingerprinted')
EOF
say "Done"
