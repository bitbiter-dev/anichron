# Real samples

Real iPhone files for the cases a made-up file can't cover: each Apple-only case in `cases()` (`../testbed.py`) names its files in `samples`. A case whose files are missing is skipped, and the checklist marks it "not covered".

The generator copies each into mira's library and shifts its dates onto the case's day. Strip GPS and serial numbers before committing.
