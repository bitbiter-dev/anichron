# E2E media

`mira/` is the made-up library the E2E Worker ingests. Global setup also copies it into `run/`, once per browser project, for `../hide.spec.ts`, and `../forget.spec.ts` copies two of its photos there. Every file is synthetic: drawn shapes, ffmpeg test patterns and a sine tone. None of them is a real photo.

`make-media.py` writes it, with the testbed's drawing helpers, in the media generator image (`tools/media/README.md`, "The E2E library").

The script decides each file's capture date, camera and kind. The specs' pinned day and expected memories (`../story.spec.ts`, `../hide.spec.ts`) follow from them, so change them together.

- The burst frames come from `burst_frame` (`tools/media/drawing.py`), a second apart, so the Worker's similarity check groups them.
- The Live Photo is a HEIC and a MOV with the same name, which is how the Worker pairs them.
- `lighthouse.jpg` records no date, so it is the one Undated memory (`../look.spec.ts`).
