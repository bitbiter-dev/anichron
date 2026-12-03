# Media tools

Made-up media for trying Anichron by hand and for the E2E suite. Every file is synthetic: drawn scenes, ffmpeg test patterns and a sine tone.

- `drawing.py`: the shared helpers, a scene, its label, EXIF and video metadata. The E2E generator (`src/Anichron.UI/e2e/media/make-media.py`) uses them too.
- `testbed.py`: the testbed's case table, the library and checklist it writes, and the scenarios.
- `Dockerfile`: the generator image, with pinned versions so a library comes out the same every time.
- `samples/`: real files for the Apple-only cases (`samples/README.md`).

## The testbed

`scripts/testbed.sh` runs everything; its header lists the steps. It writes the gitignored `testbed/`:

- `mira/` and `alice/`: the libraries, mounted at `/data/originals` by `src/docker-compose.device.yml`.
- `CHECKLIST.md`: what each feature day, page and scenario should show.
- `.env`: `TZ` and the JWT secret. `.stamp`: the generator that last wrote the library.
- `stash/`: files a scenario took out of the library.

**The case table** (`cases()` in `testbed.py`) is the one home of the feature days: each case names its day, its files, how to make them and its checklist text. The background fills every other month-day of 2021-2025 around them.

**A media feature that depends on the files adds its case to the table** in the same PR, with the checklist text that says what to look for.

## The E2E library

```bash
docker build -t anichron-media tools/media
docker run --rm -v "$PWD:/repo" -w /repo anichron-media python src/Anichron.UI/e2e/media/make-media.py
```
