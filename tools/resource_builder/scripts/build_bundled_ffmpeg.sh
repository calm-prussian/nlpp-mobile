#!/usr/bin/env bash
# Build a self-contained, minimal LGPLv2.1+ FFmpeg binary with:
#   1. The LovePlus+ Siren14 voice decoder patch (tools/ffmpeg-loveplus-siren.patch)
#   2. Statically linked Xiph.org libogg + libvorbis (BSD-3-Clause) for true mono/stereo
#      libvorbis encoding matching reference voice/BGM bitrates identically on macOS & Windows
#   3. Built-in PCM16 + Vorbis codecs and audio trim/resample filters
# Works out of the box on macOS (Xcode clang, zero Homebrew deps) and Windows (MSYS2 MINGW64).
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
BUILDER_DIR="$(cd "${SCRIPT_DIR}/.." && pwd)"
REPO_ROOT="$(cd "${BUILDER_DIR}/../.." && pwd)"
PATCH_FILE="${REPO_ROOT}/tools/ffmpeg-loveplus-siren.patch"

UNAME_S="$(uname -s | tr '[:upper:]' '[:lower:]')"
ARCH="$(uname -m)"
EXE_EXT=""
EXTRA_LDFLAGS=""

case "$UNAME_S" in
  darwin*)
    OS_TAG="macos"
    # Pin minimum macOS deployment target to 11.0 (Big Sur) so binaries built on newer
    # macOS hosts (e.g. macOS 15 / 26) run cleanly on any Apple Silicon / Intel Mac >= 11.0.
    export MACOSX_DEPLOYMENT_TARGET="${MACOSX_DEPLOYMENT_TARGET:-11.0}"
    EXTRA_LDFLAGS="-Wl,-macosx_version_min,${MACOSX_DEPLOYMENT_TARGET}"
    ;;
  mingw*|msys*|cygwin*)
    OS_TAG="windows"
    EXE_EXT=".exe"
    EXTRA_LDFLAGS="-static"
    ;;
  linux*)
    OS_TAG="linux"
    ;;
  *)
    OS_TAG="$UNAME_S"
    ;;
esac

case "$ARCH" in
  aarch64|arm64) ARCH_TAG="arm64" ;;
  x86_64|amd64)  ARCH_TAG="x64" ;;
  *)             ARCH_TAG="$ARCH" ;;
esac

OUT_DIR="${BUILDER_DIR}/bin/${OS_TAG}-${ARCH_TAG}"
WORK_DIR="$(mktemp -d)"
trap 'rm -rf "$WORK_DIR"' EXIT
DEPS_DIR="${WORK_DIR}/deps"
JOBS="$(nproc 2>/dev/null || sysctl -n hw.ncpu 2>/dev/null || echo 4)"

echo ">>> [1/3] Building static libogg 1.3.5 (BSD-3-Clause)..."
mkdir -p "$WORK_DIR/libogg" "$DEPS_DIR"
curl -fL --retry 3 https://downloads.xiph.org/releases/ogg/libogg-1.3.5.tar.gz \
  | tar -xz -C "$WORK_DIR/libogg" --strip-components=1
(
  cd "$WORK_DIR/libogg"
  ./configure --prefix="$DEPS_DIR" --enable-static --disable-shared --with-pic
  make -j"$JOBS"
  make install
)

echo ">>> [2/3] Building static libvorbis 1.3.7 (BSD-3-Clause)..."
mkdir -p "$WORK_DIR/libvorbis"
curl -fL --retry 3 https://downloads.xiph.org/releases/vorbis/libvorbis-1.3.7.tar.gz \
  | tar -xz -C "$WORK_DIR/libvorbis" --strip-components=1
(
  cd "$WORK_DIR/libvorbis"
  # Strip obsolete Apple PowerPC flag that causes modern Apple Silicon clang to error
  sed -i.bak 's/-force_cpusubtype_ALL//g' configure
  ./configure --prefix="$DEPS_DIR" --with-ogg="$DEPS_DIR" --enable-static --disable-shared --disable-oggtest --with-pic
  make -j"$JOBS"
  make install
)

# On Windows MSYS2/MINGW64, native mingw-w64-gcc expects Windows-style paths (C:/...)
# rather than MSYS POSIX /tmp/... paths when flags come from pkg-config / extra-cflags.
DEPS_CC_DIR="$DEPS_DIR"
if [ "$OS_TAG" = "windows" ] && command -v cygpath >/dev/null 2>&1; then
  DEPS_CC_DIR="$(cygpath -m "$DEPS_DIR")"
fi

# Dedicated static pkg-config shim scoped strictly to $DEPS_CC_DIR so FFmpeg links ONLY
# our static libogg/libvorbis archives (never picks up host Homebrew/system dylibs,
# and works on bare macOS without Homebrew pkg-config).
PKG_SHIM="${WORK_DIR}/deps-pkg-config"
cat > "$PKG_SHIM" <<EOF
#!/usr/bin/env bash
DEPS="${DEPS_CC_DIR}"
want_cflags=0
want_libs=0
want_exists=0
want_modver=0
want_ver=0
pkgs=()
for arg in "\$@"; do
  case "\$arg" in
    --cflags) want_cflags=1 ;;
    --libs) want_libs=1 ;;
    --exists|--atleast-version=*|--exact-version=*|--max-version=*) want_exists=1 ;;
    --modversion) want_modver=1 ;;
    --version) want_ver=1 ;;
    --static|--silence-errors|--errors-to-stdout|--print-errors) ;;
    -*) ;;
    *) pkgs+=("\$arg") ;;
  esac
done
if [ "\$want_ver" -eq 1 ] && [ "\${#pkgs[@]}" -eq 0 ]; then
  echo "0.29.2"
  exit 0
fi
if [ "\${#pkgs[@]}" -eq 0 ]; then
  exit 0
fi
for p in "\${pkgs[@]}"; do
  case "\$p" in
    ogg|vorbis|vorbisenc|vorbisfile) ;;
    *) exit 1 ;;
  esac
done
if [ "\$want_modver" -eq 1 ]; then
  echo "1.3.7"
  exit 0
fi
out=""
if [ "\$want_cflags" -eq 1 ]; then
  out="\$out -I\${DEPS}/include"
fi
if [ "\$want_libs" -eq 1 ]; then
  out="\$out -L\${DEPS}/lib -lvorbisenc -lvorbis -logg -lm"
fi
if [ -n "\$out" ]; then
  echo "\${out# }"
fi
exit 0
EOF
chmod +x "$PKG_SHIM"

echo ">>> [3/3] Downloading FFmpeg n7.1 tarball and applying LovePlus Siren14 patch..."
mkdir -p "$WORK_DIR/ffmpeg"
curl -fL --retry 3 https://github.com/FFmpeg/FFmpeg/archive/refs/tags/n7.1.tar.gz \
  | tar -xz -C "$WORK_DIR/ffmpeg" --strip-components=1
patch -d "$WORK_DIR/ffmpeg" -p1 < "$PATCH_FILE"

cd "$WORK_DIR/ffmpeg"
CFG_ARGS=(
  --disable-everything
  --disable-doc
  --disable-network
  --disable-autodetect
  --disable-debug
  --enable-small
  --enable-ffmpeg
  --enable-ffprobe
  --enable-swresample
  --pkg-config="$PKG_SHIM"
  --enable-libvorbis
  --enable-protocol=file
  --enable-demuxer=g722,rawvideo,wav,ogg
  --enable-decoder=siren,msnsiren,pcm_s16le,pcm_s16le_planar,pcm_f32le,vorbis
  --enable-muxer=s16le,wav,ogg,null
  --enable-encoder=pcm_s16le,libvorbis,vorbis
  --enable-filter=aformat,aresample,atrim,asetpts,anull,pan,volume
  "--extra-cflags=-I${DEPS_CC_DIR}/include"
)
if [ -n "$EXTRA_LDFLAGS" ]; then
  CFG_ARGS+=("--extra-ldflags=-L${DEPS_CC_DIR}/lib ${EXTRA_LDFLAGS}")
else
  CFG_ARGS+=("--extra-ldflags=-L${DEPS_CC_DIR}/lib")
fi

if ! ./configure "${CFG_ARGS[@]}"; then
  echo "=== ffbuild/config.log (last 80 lines) ===" >&2
  tail -n 80 ffbuild/config.log >&2 || true
  exit 1
fi
make -j"$JOBS"

mkdir -p "$OUT_DIR"
cp "ffmpeg${EXE_EXT}" "${OUT_DIR}/ffmpeg${EXE_EXT}"
cp "ffmpeg${EXE_EXT}" "${OUT_DIR}/ffmpeg-loveplus${EXE_EXT}"
if [ -f "ffprobe${EXE_EXT}" ]; then
  cp "ffprobe${EXE_EXT}" "${OUT_DIR}/ffprobe${EXE_EXT}"
  chmod +x "${OUT_DIR}/ffprobe${EXE_EXT}"
fi
chmod +x "${OUT_DIR}/ffmpeg${EXE_EXT}" "${OUT_DIR}/ffmpeg-loveplus${EXE_EXT}"

echo ">>> Verifying bundled FFmpeg encoders & dynamic linkage..."
"${OUT_DIR}/ffmpeg${EXE_EXT}" -hide_banner -encoders | grep -E "libvorbis|pcm_s16le"
if [ "$OS_TAG" = "macos" ] && command -v otool >/dev/null 2>&1; then
  otool -L "${OUT_DIR}/ffmpeg${EXE_EXT}"
elif [ "$OS_TAG" = "windows" ] && command -v objdump >/dev/null 2>&1; then
  objdump -p "${OUT_DIR}/ffmpeg${EXE_EXT}" | grep "DLL Name:" || true
fi

echo ">>> Successfully built self-contained FFmpeg + libvorbis (${OS_TAG}-${ARCH_TAG}) -> ${OUT_DIR}"
