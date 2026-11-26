# Componentes de terceiros

O `Conversor.exe` embute os binários abaixo (pasta `res/`). Cada um continua sob a sua própria licença; os textos completos estão em `licenses/`.

| Componente | Versão | Uso | Licença | Código-fonte |
|---|---|---|---|---|
| FFmpeg | n7.1 (build mínimo, `--enable-gpl`) | GIF <-> MP4 | GPL v2 ou posterior (por incluir x264) | https://github.com/FFmpeg/FFmpeg/tree/n7.1 |
| x264 | commit c24e06c2 | encoder H.264 dentro do ffmpeg | GPL v2 ou posterior | https://github.com/mirror/x264 |
| libwebp | v1.6.0 | PNG <-> WEBP | BSD 3-Clause (+ concessão de patentes) | https://github.com/webmproject/libwebp/tree/v1.6.0 |
| PDFium | 160.0.8179.0 (binário de bblanchon/pdfium-binaries) | PDF -> PPTX | BSD 3-Clause / Apache 2.0 | https://github.com/bblanchon/pdfium-binaries |

O ffmpeg roda como um processo separado (`ffmpeg.exe`), extraído para `%LOCALAPPDATA%\ConversorDeArquivos`. As opções exatas usadas para compilar o ffmpeg, o x264 e a libwebp estão em `scripts/build-natives.sh`.
