# Real samples

Real iPhone files for the cases a made-up file can't cover: each Apple-only case in `cases()` (`../testbed.py`) names its files in `samples`. A case whose files are missing is skipped, and the checklist marks it "not covered".

The generator copies each into mira's library and shifts its dates onto the case's day. Strip GPS and serial numbers before committing.

## Sources

- `IMG_2682.heic`: from [Immich's test-assets](https://github.com/immich-app/test-assets) (`formats/heic/IMG_2682.heic`), under the AGPL-3.0. Modified: its GPS tags are removed.
- Every other file: shot for this testbed on an iPhone, GPS removed. The burst frames are JPEG because the iPhone writes bursts that way.
