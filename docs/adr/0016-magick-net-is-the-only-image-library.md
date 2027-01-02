# Magick.NET is the Worker's only image library

Status: accepted (#401 and #399, decided on #382)

## Decision

The Worker decodes, resizes and encodes every photo and video poster with Magick.NET (`Magick.NET-Q8-AnyCPU`, bundling libheif and the other coders). The blurhash is computed by `Blurhash.Core` from its pixels.

## Why

- One package carries the same native build, and so the same libheif, for linux-x64, linux-arm64 and osx-arm64. It is Apache-2.0 and needs no licence key to build, so a fork of this AGPL-3.0 project builds as it is.
- It decodes HEIC and writes JPEG XL, which the Worker needs anyway.

## Rejected

| Option | Why not |
|---|---|
| ImageSharp beside Magick.NET | ImageSharp needs a Six Labors licence key to build, and two image libraries carry two decode paths |
| NetVips | `NetVips.Native` builds libheif without libde265, so it can't decode an iPhone HEIC |
| `Blurhash.Magick` | Built against an older Magick.NET major version; the mismatch fails at run time, not at build time |
| FFmpeg in the base image for HEIC | Old versions can't open an iPhone photo, or return one tile of its grid |
| FFmpeg 9.x for HEIC | Only as a third-party static build, without distro security updates |
| System libheif (LibHeifSharp or `heif-dec`) | Different libheif versions in the image and on Macs, as with Emgu CV in ADR 0009 |
| `Magick.NET-Q8-x64` + `-arm64` | Both define the same types, so referencing both fails the build |

## Consequences

- **An allow-list by bytes:** `MagickImageDecoder` picks the format from the magic bytes (`KindOf`) and reads with that explicit format. AVIF stills (major brand `avif`) are read as `MagickFormat.Avif`. Anything else, an animated AVIF (`avis`) and every vector or script format included, is `UnreadableImageException` before a coder sees it.
- **A pixel budget:** a picture whose header declares more than `MagickImageDecoder.PixelBudget` is `UnreadableImageException` before it is decoded. Sizes the header ping misses count too: a HEIF's coded size (`HeifCodedSize`) and composed canvas (`HeifCanvasSize`), and a TIFF's tile size (`TiffDirectory`).
  - What could hide a size is refused the same way, before the ping: a HEIF with no coded size, a composed canvas that cannot be found or more items than libheif reads (`HeifItemTable.ItemLimit`), and a TIFF with more samples per pixel than `TiffDirectory.SampleLimit`.
  - A TIFF's largest tile or strip is bounded in bytes too (`TiffDirectory.ByteBudget`), so large samples cannot multiply it. Magick holds a tile as wide as the picture, so it counts so. libtiff replaces some invalid tags with a default, so an invalid one counts as the largest value.
  - A JPEG's scans times its pixels stay under `ImageCompleteness.ScanBudget`, which leaves room for an ordinary progressive JPEG at the full pixel budget.
  - A scan counts whole blocks, so a frame smaller than its blocks counts what libjpeg decodes.
  - A TIFF's strips and tiles share that one budget (`TiffWork`): each counts the bytes that go into a decoder, whatever the compression, and bytes that several share count each time. A JPEG counts the pixels decoded when they are more. JPEGs that overlap to more than the file's length are refused, so the check stays linear.
  - Tiles count the bytes that come out of them when those are more (`TiffDirectory.DecodedTileBytes`): a decoder writes every tile whole, however little of it the picture covers. The picture itself bounds what comes out of strips.
  - An old-style JPEG with separate planes counts what libtiff decodes again for each strip, in pixels or bytes, the JPEG beside its strips included. The largest frame of the other JPEGs in a TIFF counts as a hidden size, because libjpeg can hold it whole however small its strip is.
  - A BMP that holds a whole JPEG or PNG (`BmpHeader`) is off the allow-list, because the header ping itself would decode it.
  - An animated WebP is cut to its first frame before Magick sees it (`WebpAnimation`), because its decoder holds every frame. That frame ends at its own bitstream: libwebp also reads frames nested after it.
  - `IsoBox` is the only walker of a HEIF's boxes before the decode. It throws on a box smaller than its header or ending after what holds it, so no reader stops early.
- **A memory allowance:** the pixel budget bounds one picture, and `PictureMemory` all those `MagickImageDecoder` decodes at once in a Worker (`Worker:PictureMemoryGigabytes`). A decode reserves its estimate first, and its `UprightImage` returns it. Compact previews and burst checks read small proxies and stay outside.
  - Reservations are granted strictly in arrival order, so no picture waits forever. One estimated above the allowance takes all of it and decodes alone; none is refused.
  - The estimates (`MagickImageDecoder.Kind`) are measured in the Worker's image, because Magick's own memory limit does not cover what libheif, libjpeg and libtiff hold. Measure them again when a Magick.NET update changes a decoder.
  - A HEIF's estimate follows its codec (`HeifCodec`), never its brand.
  - A JPEG that is progressive or splits its components over scans, in a file or a TIFF, takes at least its coefficients (`JpegScans.CoefficientBytes`) and the pixels held beside them: libjpeg holds all coefficients at once, so they grow with the samples.
- **Magick gets no metadata but the colour profile:** each format's `*Metadata.Strip` takes the rest out of the file first, since no proxy needs it. A new format gets one too, unless it can hold no metadata (BMP).
  - What stays is an allow-list, with two exceptions: in a JPEG only comments and application segments are metadata, and in a HEIF only the EXIF and `mime` items, which are renamed so that no offset moves.
  - A HEIF with a `mini` box is `UnreadableImageException` before the ping (`HeifMetadata`): libheif reads its picture and metadata from that box, and the Worker's readers only from `meta`.
  - `EmbeddedMetadata` reads the orientation from what was taken out or a TIFF's own tag, and a colour profile that only a Photoshop block holds. It owns their precedence, except that of a PNG's own texts (`PngMetadata`). Of several texts, segments or blocks that say the same, it reads one.
  - A GIF keeps one colour profile, the last before its picture (`GifMetadata`).
  - A PNG text over `PngMetadata.TextLimit` counts as missing, a capture date in it too, and is inflated no further.
- **Metadata is read in one place:** ingestion and burst detection read a file through `MediaMetadata` (`metadata-is-read-in-one-place`), which uses none of the library's whole-file readers (`metadata-is-read-part-by-part`).
  - Of a picture it reads only the fields the Worker uses, each once: the first of several wins, and for XMP and IPTC the first that holds a date (in a GIF, the first XMP that names one). A new field joins the allow-list in `ExifFields` or `PictureDirectories`.
  - `XmpPacket` reads a packet as UTF-8 and a date as plain text: a date in a UTF-16 packet, or given as an `rdf:value`, is not read.
  - Of a HEIF's `Exif` and `mime` items it reads the first in the file, and it refuses one with more items than `HeifItemTable.ItemLimit`.
  - Of a QuickTime or MP4 video `QuickTimeMetadata` reads only the fields the Worker uses: the first header of each kind, of its tracks the first with a size, and Canon's EXIF by the same allow-list.
  - A chunk of an AVI, WebP or PNG that would end after the file is refused before any memory is taken for it. A PNG with one is a broken file; an AVI or WebP keeps what came before it.
  - An AVI's size and date come from MetadataExtractor's `AviRiffHandler`; its length comes from the stream header's own numbers. No XMP of a video is read, because no date comes from it.
  - A picture is read by what its bytes are. One that holds a video, or a format off the list, has no metadata.
- **A cut file fails:** Magick only warns on early end-of-data, so `ImageCompleteness` checks every format whose end it can see. Read warnings are ignored.
  - A TIFF's tiles are checked (`ImageCompleteness.EnsureTiff`), because Magick drops libtiff's error on a cut tile and leaves it black.
  - Its strips are left to libtiff, which also reads a whole strip whose byte count is wrong. Its errors mean a broken file unless memory ran out (`MagickImageDecoder.BlamesTheFile`).
- **Upright exactly once:** every image goes through `AutoOrient`, by the orientation `Strip` returns or else the one its coder reads. libheif has already applied a HEIF's `irot`/`imir`, which wins over EXIF, so `HeifMetadata` returns no orientation.
- **Colour:** an RGB source's ICC profile is carried onto the proxies, not applied, and a HEIC's HDR gain map is ignored. A CMYK source is transformed to sRGB through its profile, or US Web Coated (SWOP) when it has none. A grayscale source keeps its gray profile, which still describes its pixels.
  - A profile that cannot be applied counts as missing, and so does one of a CMYK source that isn't for CMYK.
- **No other metadata on a proxy:** EXIF, XMP and IPTC are stripped, so no proxy carries a stale orientation or the GPS position. A video proxy takes none of its source's container tags, chapters, subtitles, closed captions or data streams (`FfmpegVideoProcessor`, `VideoCodec`).
- **A JPEG decodes scaled:** at the smallest libjpeg scale that still covers every proxy's bound (`jpeg:size`), so its pixels are never held at full resolution. libjpeg keeps a progressive JPEG's coefficients at full size, which the pixel budget bounds. Each proxy's bounded edge stays exact. Other formats decode at full size.
- **Pixels:** 8-bit; alpha is flattened onto white; only the first frame of a GIF, an animated WebP or a multi-page TIFF is kept.
- A large native library in the Worker image. The publish stage keeps only the target platform's copy.
- libheif and libde265 are LGPL-3.0. Shipping the HEVC decoder was accepted by the maintainer.
- Only the codec types touch Magick.NET (`magick-stays-in-its-codecs` names them). Callers see `UprightImage`, `PixelSize` and `UnreadableImageException`.
