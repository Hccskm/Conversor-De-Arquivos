# Conversor de Arquivos (File Converter)

[Português](README.md) | **English**

A Windows program that converts files between common formats, with a simple dark interface. It is a single `.exe`: no installation needed, and it works offline. The interface is available in English and Portuguese.

![Start screen](docs/tela-inicial-en.png)

## Conversions

| From | To | How | Requirement |
|---|---|---|---|
| PNG | ICO | Multi-size icon (16 to 256 px) | none |
| ICO | PNG | Extracts the largest image in the icon | none |
| PNG | WEBP | libwebp; automatically picks lossy (quality 90) or lossless, whichever is smaller | none |
| WEBP | PNG | libwebp (animated WEBP: first frame) | none |
| Animated WEBP | MP4 | libwebp + ffmpeg/x264 (H.264, CRF 18); transparency becomes a black background | none |
| GIF | MP4 | ffmpeg + x264 (H.264, CRF 18) | none |
| MP4 | GIF | ffmpeg, two-pass optimized palette, up to 720 px and 20 fps | none |
| DOCX | PDF | Microsoft Word (or LibreOffice) | Word or LibreOffice |
| PDF | DOCX | Microsoft Word (or LibreOffice) | Word or LibreOffice |
| PPTX | PDF | Microsoft PowerPoint (or LibreOffice) | PowerPoint or LibreOffice |
| PDF | PPTX | PDFium: each page becomes a slide with an image of the page | none |

## How to use

1. Download `Conversor.exe` from the [Releases](../../releases) page and open it.
2. Click the **Source** card to pick a file, or drag files onto the window. Several files can be converted at once.
3. Check the target format in the **Convert to** list. The button in the middle swaps the direction.
4. Click **Convert**. The new file is saved next to the original and never overwrites anything (if the name exists, it becomes `name (1).ext`).

Shortcuts: `Ctrl+O` opens the file picker and `Enter` starts the conversion.

**Language:** the program opens in the Windows display language (English or Portuguese). To switch, use the **PT / EN** selector in the top-right corner; the choice is remembered.

> The `.exe` is not digitally signed, so Windows may show "Unknown publisher" or "Windows protected your PC". For your own copy, right-click the `.exe`, choose **Properties**, tick **Unblock** and confirm.

## Requirements

- Windows 10 or 11, 64-bit (uses the .NET Framework 4.x that ships with Windows).
- For DOCX/PPTX: Microsoft Office or LibreOffice installed.

## Building

The project is compiled on Linux with Mono's C# compiler:

```sh
sudo apt install mono-devel
./build.sh          # produces out/Conversor.exe
```

The native binaries used for the conversions (ffmpeg, PDFium and libwebp) live in `res/` as compressed files and are embedded into the `.exe`. The first time they are needed, the program extracts them to `%LOCALAPPDATA%\ConversorDeArquivos`. To rebuild them from the original source code, see `scripts/build-natives.sh`.

## Layout

```
src/
  MainForm.cs     user interface (custom drawn, dark theme)
  Formats.cs      formats and conversion pairs
  Converter.cs    picks the right converter for each pair
  IcoCodec.cs     PNG <-> ICO
  Webp.cs         PNG <-> WEBP (libwebp)
  Media.cs        GIF <-> MP4 (ffmpeg)
  Office.cs       DOCX/PPTX <-> PDF (Word, PowerPoint or LibreOffice)
  PdfToPptx.cs    PDF -> PPTX (PDFium + .pptx packaging)
  Embedded.cs     extracts and loads the embedded binaries
  Lang.cs         interface language (Portuguese / English)
res/              icon, .pptx template and native binaries (.gz)
scripts/          script to rebuild the native binaries
licenses/         third-party licenses
```

## Third-party components

The `.exe` includes binaries from open-source projects. Their licenses are in `licenses/` and the details are in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

## Author

[hccskm](https://github.com/Hccskm)
