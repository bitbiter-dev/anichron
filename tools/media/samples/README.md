# Real samples

Real iPhone files for the cases a made-up file can't cover. The testbed's case table names each one; a case whose file is missing is skipped, and the checklist marks it "not covered".

| File | Case |
|---|---|
| `burst-1.heic`, `burst-2.heic`, … | `apple-burst`: frames grouped by the MakerNote `BurstUUID` |
| `portrait.heic`, `IMG_2682.heic` | `iphone-heic`: real HEIF transforms |
| `live-photo.heic`, `live-photo.mov` | `iphone-live`: a real Live Photo |
| `portrait-video.mov` | `iphone-video`: a real portrait video |

The generator copies each into mira's library and shifts its dates onto the case's day. Strip GPS and serial numbers before committing.
