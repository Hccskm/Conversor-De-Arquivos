#!/bin/sh
# Recria os binários nativos que ficam em res/ (cross-compilação no Linux para Windows x64).
# Requisitos (Ubuntu/Debian): mingw-w64, nasm, git, curl, make, pkg-config, gzip.
set -e
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
WORK="${WORK:-$ROOT/.natives}"
PREFIX="$WORK/win64"
mkdir -p "$WORK" "$PREFIX"
cd "$WORK"

# ---------------------------------------------------------------- x264 (encoder H.264 usado pelo ffmpeg)
[ -d x264 ] || git clone --depth 1 https://github.com/mirror/x264.git
cd x264
./configure --host=x86_64-w64-mingw32 --cross-prefix=x86_64-w64-mingw32- --prefix="$PREFIX" \
  --enable-static --disable-cli --bit-depth=8 --chroma-format=420
make -j"$(nproc)" && make install
cd ..

# ---------------------------------------------------------------- ffmpeg mínimo (GIF <-> MP4)
[ -d ffmpeg ] || git clone --depth 1 --branch n7.1 https://github.com/FFmpeg/FFmpeg.git ffmpeg
cd ffmpeg
PKG_CONFIG_PATH="$PREFIX/lib/pkgconfig" ./configure --target-os=mingw32 --arch=x86_64 \
  --cross-prefix=x86_64-w64-mingw32- --enable-cross-compile --pkg-config=pkg-config --pkg-config-flags=--static \
  --prefix="$PREFIX" --disable-everything --disable-autodetect --disable-network --disable-doc --disable-debug \
  --disable-ffplay --disable-ffprobe --disable-avdevice --disable-shared --enable-static \
  --enable-gpl --enable-libx264 --enable-w32threads \
  --enable-decoder=gif,h264,hevc,mpeg4,vp8,vp9,mjpeg,av1,rawvideo --enable-encoder=gif,libx264,rawvideo \
  --enable-demuxer=gif,mov,matroska,avi,rawvideo --enable-muxer=mp4,gif,rawvideo \
  --enable-parser=h264,hevc,mpeg4video,vp8,vp9,mjpeg,gif \
  --enable-bsf=h264_mp4toannexb,hevc_mp4toannexb,vp9_superframe_split,extract_extradata \
  --enable-protocol=file,pipe \
  --enable-filter=palettegen,paletteuse,scale,fps,split,format,null,pad,setpts,buffer,buffersink,crop,trim \
  --extra-cflags="-I$PREFIX/include" --extra-ldflags="-L$PREFIX/lib -static"
make -j"$(nproc)"
gzip -9 -c ffmpeg.exe > "$ROOT/res/ffmpeg.exe.gz"
cd ..

# ---------------------------------------------------------------- libwebp 1.6.0 numa DLL única (webpconv.dll)
[ -d libwebp ] || git clone --depth 1 --branch v1.6.0 https://github.com/webmproject/libwebp.git
cd libwebp
x86_64-w64-mingw32-gcc -O2 -shared -I. -DNDEBUG -o webpconv.dll \
  src/dec/*.c src/dsp/*.c src/enc/*.c src/utils/*.c src/demux/*.c sharpyuv/*.c \
  -static-libgcc -Wl,--export-all-symbols -s
gzip -9 -c webpconv.dll > "$ROOT/res/webpconv.dll.gz"
cd ..

# ---------------------------------------------------------------- PDFium (binário pronto, renderiza páginas de PDF)
mkdir -p pdfium && cd pdfium
curl -sSL -o pdfium-win-x64.tgz https://github.com/bblanchon/pdfium-binaries/releases/latest/download/pdfium-win-x64.tgz
tar -xzf pdfium-win-x64.tgz
gzip -9 -c bin/pdfium.dll > "$ROOT/res/pdfium.dll.gz"
cd ..

echo "Binários atualizados em $ROOT/res"
