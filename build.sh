#!/bin/sh
# Compila o Conversor.exe (Windows, .NET Framework 4.x, x64) usando o compilador C# do Mono (mcs).
# Os binários nativos (ffmpeg, pdfium, libwebp) ficam em res/ compactados (.gz) e vão embutidos no .exe.
# Para recriar esses binários, veja scripts/build-natives.sh.
set -e
cd "$(dirname "$0")"
mkdir -p out
mcs -target:winexe -sdk:4.5 -optimize+ -platform:x64 -codepage:utf8 -win32icon:res/app.ico \
  -resource:res/ffmpeg.exe.gz,ffmpeg.exe.gz \
  -resource:res/pdfium.dll.gz,pdfium.dll.gz \
  -resource:res/webpconv.dll.gz,webpconv.dll.gz \
  -resource:res/base.pptx,base.pptx \
  -r:System.Windows.Forms.dll -r:System.Drawing.dll -r:System.dll -r:System.Core.dll \
  -r:System.IO.Compression.dll -r:System.Xml.dll -r:System.Xml.Linq.dll \
  -out:out/Conversor.exe src/*.cs
echo "Gerado: out/Conversor.exe"
