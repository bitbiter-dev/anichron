# Media tools

Made-up media for trying Anichron by hand and for the E2E suite. Every generated file is synthetic: drawn scenes, ffmpeg test patterns and a sine tone. Only `samples/` and `showcase/` hold real files.

- `drawing.py`: the shared helpers, a scene, its label, EXIF and video metadata. The E2E generator (`src/Anichron.UI/e2e/media/make-media.py`) uses them too.
- `testbed.py`: the testbed's case table, the library and checklist it writes, and the scenarios.
- `expectations.py`: what a scenario leaves, as its checklist sentences and as the comparison `check` makes.
- `Dockerfile`: the generator image, and its bare first stage `names`, which reads the case ids and scenario names. Its versions are pinned so a library comes out the same every time.
- `test_*.py`: their tests (`unittest`), run in the generator image by `scripts/media.test.sh`, so CI's helper-script tests run them. The testbed's stamp leaves them out.
- `samples/`: real files for the Apple-only cases (`samples/README.md`).
- `showcase/`: public-domain nature photos for the README's screenshots (`showcase/README.md`). `showcase.py` copies them into a library dated around the shot day; `scripts/readme-screenshots.sh` runs it.

## The testbed

`scripts/testbed.sh` runs everything; `scripts/testbed.sh --help` prints its usage and steps. The scenarios and what each should show are in `testbed/CHECKLIST.md`; a wrong name lists them. Run again, a scenario starts over from its Before state; `baseline` undoes them all and keeps the database. It writes the gitignored `testbed/`:

- `mira/` and `alice/`: the libraries, mounted at `/data/originals` by `src/docker-compose.device.yml`.
- `CHECKLIST.md`: what each feature day, page and scenario should show.
- `.env`: `TZ` and the JWT secret. `.stamp`: the generator that last wrote the library. `.recipes.json`: each file's recipe (`recipe()` in `testbed.py`) and digest when it was last made.
- `scratch/`: an empty folder for the user the admin checks make.
- `.outage`: the timer that ends a running `outage`.
- `stash/`: files a scenario took out of the library. `.scenarios`: the folders of the scenarios that have run.
- `.crawled`: mira's storage config, while a crawl has read what the scenarios and the generator last wrote. `.nora-crawled`: nora's storage configs whose whole library a crawl has read.
- `knobs.env`: fast mode's lifetimes, while `scripts/testbed.sh fast` is on.
- `reports/`: the hands-on runs' reports (`tools/hands-on/README.md`).
- `nas/`: on the drill host, the empty mount point of the share's bind (`src/docker-compose.nas.yml`).
- `.count-<user>.json`: the user's last `count`, which the next one compares with.

**The storage-failure drill** runs the hands-on area `storage-failure` on the device `nas-host`: a Linux host with Docker Engine and its own checkout, the app opened through Tailscale. nora's storage root is a NAS share; mira and alice never touch it.

1. Mount the NFS export soft (`soft,timeo=…,retrans=…`) at `<dir>/nora`, where `<dir>` is a local folder outside the checkout on a shared mount (systemd's default). An SMB share works too, and its run skips the NFS-only checks. When the share refuses the Worker's uid, set `WORKER_RUN_AS` in `testbed/.env` (`docs/self-hosting.md`, "Storage").
2. Run `scripts/testbed.sh nas <dir>` once, then `scripts/hands-on.sh`. What `nas`, nora's step, `count` and `stage-video` do: `scripts/testbed.sh --help`.

**The scenarios** (`SCENARIOS` in `testbed.py`) each declare what they leave (`Expectation`). `scripts/testbed.sh check <api-image> <worker-image>` runs them all on a throwaway stack and compares; `scripts/testbed-check.sh` says how. CI's `Testbed` job runs it on a change's images, and the release wizard on the published ones.

- A scenario an open bug breaks carries `KnownFailure`, with the bug's issue. Once the bug is fixed the check fails until the mark is removed.
- A change of what ingestion does to changed files adds or corrects its scenario.

**The case table** (`cases()` in `testbed.py`) is the one home of the feature days: each case names its day, its files, how to make them and its checklist text. The background (`background()`) fills every other month-day around them, each still and burst in a standard ratio (`STANDARD`). On each month's odd-shape day (`odd_days()`), every year's still takes its year's unconventional shape (`odd_shape()`, from `ODD`). When a media feature adds a case: `.claude/docs/design-process.md`, "What every issue carries".

## The E2E library

```bash
docker build -t anichron-media tools/media
docker run --rm -v "$PWD:/repo" -w /repo anichron-media python src/Anichron.UI/e2e/media/make-media.py
```
