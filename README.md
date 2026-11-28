# Conversor de Arquivos

**Português** | [English](README.en.md)

Programa para Windows que converte arquivos entre formatos comuns, com uma interface escura e simples. É um único `.exe`: não precisa instalar nada e funciona offline. A interface está em português e em inglês.

![Tela inicial](docs/tela-inicial.png)

## Conversões

| De | Para | Como é feito | Requisito |
|---|---|---|---|
| PNG | ICO | Ícone com vários tamanhos (16 a 256 px) | nenhum |
| ICO | PNG | Extrai a maior imagem do ícone | nenhum |
| PNG | WEBP | libwebp; escolhe sozinho entre com perda (qualidade 90) e sem perda, ficando com o menor | nenhum |
| WEBP | PNG | libwebp (WEBP animado: primeiro quadro) | nenhum |
| WEBP animado | MP4 | libwebp + ffmpeg/x264 (H.264, CRF 18); transparência vira fundo preto | nenhum |
| GIF | MP4 | ffmpeg + x264 (H.264, CRF 18) | nenhum |
| MP4 | GIF | ffmpeg, paleta otimizada em duas passadas, até 720 px e 20 fps | nenhum |
| DOCX | PDF | Microsoft Word (ou LibreOffice) | Word ou LibreOffice |
| PDF | DOCX | Microsoft Word (ou LibreOffice) | Word ou LibreOffice |
| PPTX | PDF | Microsoft PowerPoint (ou LibreOffice) | PowerPoint ou LibreOffice |
| PDF | PPTX | PDFium: cada página vira um slide com a imagem da página | nenhum |

## Como usar

1. Baixe o `Conversor.exe` na página de [Releases](../../releases) e abra.
2. Clique no card **Origem** para escolher o arquivo (ou arraste arquivos para a janela). Dá para converter vários de uma vez.
3. Confira o formato de destino na lista **Converter para**. O botão do meio inverte o sentido.
4. Clique em **Converter**. O arquivo novo é salvo na mesma pasta do original, sem sobrescrever nada (se o nome já existir, vira `nome (1).ext`).

Atalhos: `Ctrl+O` abre o seletor de arquivos e `Enter` converte.

**Idioma:** o programa abre no idioma do Windows (português ou inglês). Para trocar, use o seletor **PT / EN** no canto superior direito; a escolha fica salva.

> O `.exe` não tem assinatura digital, então o Windows pode mostrar "Editor desconhecido" ou "O Windows protegeu o computador". Para o seu próprio arquivo, clique com o botão direito no `.exe`, **Propriedades**, marque **Desbloquear** e confirme.

## Requisitos

- Windows 10 ou 11, 64 bits (usa o .NET Framework 4.x que já vem com o Windows).
- Para DOCX/PPTX: Microsoft Office ou LibreOffice instalado.

## Como compilar

O projeto é compilado no Linux com o compilador C# do Mono:

```sh
sudo apt install mono-devel
./build.sh          # gera out/Conversor.exe
```

Os binários nativos usados nas conversões (ffmpeg, PDFium e libwebp) ficam em `res/` compactados e são embutidos no `.exe`. Na primeira vez que são usados, o programa os extrai para `%LOCALAPPDATA%\ConversorDeArquivos`. Para recriá-los a partir do código-fonte original, veja `scripts/build-natives.sh`.

## Estrutura

```
src/
  MainForm.cs     interface (desenhada à mão, tema escuro)
  Formats.cs      formatos e pares de conversão
  Converter.cs    escolhe o conversor certo para cada par
  IcoCodec.cs     PNG <-> ICO
  Webp.cs         PNG <-> WEBP (libwebp)
  Media.cs        GIF <-> MP4 (ffmpeg)
  Office.cs       DOCX/PPTX <-> PDF (Word, PowerPoint ou LibreOffice)
  PdfToPptx.cs    PDF -> PPTX (PDFium + montagem do .pptx)
  Embedded.cs     extração e carregamento dos binários embutidos
  Lang.cs         idioma da interface (português / inglês)
res/              ícone, modelo de .pptx e binários nativos (.gz)
scripts/          script para recompilar os binários nativos
licenses/         licenças dos componentes de terceiros
```

## Componentes de terceiros

O `.exe` inclui binários de projetos de código aberto. As licenças estão na pasta `licenses/` e os detalhes em [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

## Autor

[hccskm](https://github.com/Hccskm)
