# Anichron

A self-hosted photo library that resurfaces a user's own photos and videos from their storage as daily flashbacks.

## Language

**Memory**:
One thing shown in a flashback: a photo, a video, a Live Photo, or a burst, which is shown by its cover.
_Avoid_: Item, asset (in the UI), card

**On This Day**:
The user's memories whose capture date falls on a given day and month in an earlier year: today's, or one of the recent days the user picks. In a year without 29 February, memories from 29 February fall on 28 February.
_Avoid_: Today's memories, anniversary

**Recent day**:
A day before today whose On This Day has memories. Today's recent days run newest first and reach back at most a year.
_Avoid_: Earlier day, past day

**Seen**:
A day whose On This Day the user has played as a story up to its last memory, however they got there. It belongs to that one date: the same day and month next year starts unseen. A seen day stays seen when memories arrive in it later.
_Avoid_: Watched, viewed, read, looked at

**Viewer**:
The full-screen player every list of memories opens into. Pulling it down, swiping between memories and its controls behave the same everywhere; what differs is the memories it shows, its buttons, and whether it plays as a story or lets the user browse.
_Avoid_: Lightbox, preview, frames

**Story**:
The viewer playing memories one after another, each for a set time, until the user moves on or pauses.
_Avoid_: Slideshow, carousel, reel

**Browsing**:
The viewer with no timer: the user moves between memories themselves, and a Live Photo plays only when they ask.
_Avoid_: Preview, gallery mode

**Year group**:
The memories of one year within a day's story, shown together and skipped together.
_Avoid_: Chapter, section

**Burst**:
Photos of the same scene from one storage config, taken moments apart, shown as one memory. Either the camera marked them as one burst, or each one looks like a neighbouring frame taken shortly before or after it.
_Avoid_: Moment, similar group, near-duplicates

**Cover**:
The member of a burst that represents it wherever the burst is shown as one memory: the earliest member the viewing user has not hidden.
_Avoid_: Primary photo, key photo

**Live Photo**:
A photo and the short video the camera recorded with it, shown as one memory. Its video is part of the photo, never a memory of its own; without its video, the photo is shown as a still photo.
_Avoid_: Pair, HEIC+MOV, motion photo

**Poster**:
The still frame that stands for a video wherever it is shown before it plays. Only a video that is a memory of its own has one; a Live Photo's photo is already its image.
_Avoid_: Cover, thumbnail, preview frame

**Hidden**:
A memory, or one frame of a burst, that the user took out of their own stories. It stays in the library, listed in Hidden memories newest hidden first, and the user can bring it back from there.
_Avoid_: Archived, removed, deleted

**Capture date**:
The date and time on the clock where a photo or video was taken, as its camera or app recorded it, with the offset from UTC when one was recorded and the time zone where it was taken when its location is known. A moment recorded only in UTC is read in that zone, or in the library's time zone without a location. A capture date recorded without a time names the day only, and its asset is never part of a burst.
_Avoid_: Date taken, timestamp, creation date

**Capture zone**:
The time zone where a photo or video was taken, found from its GPS position. It never changes a recorded clock time or offset; when they disagree, both are kept.
_Avoid_: Timezone, location zone, offset

**Undated**:
An asset whose file records no capture date. It is kept and can be shown, but never appears in On This Day or a burst. The owner finds it in the Undated section, newest modified time first.
_Avoid_: No date, unknown date

**Modified time**:
When a photo or video's file was last changed in storage, as the file itself says. It only orders the Undated section and is never a capture date.
_Avoid_: Date taken, last-modified date, file date

**Storage**:
Wherever a user's original photos and videos are kept, on whatever machine or disk holds them.
_Avoid_: NAS, drive, share

**Storage config**:
A folder in storage that an admin assigned to one user, whose photos and videos become that user's memories. A user without one has no memories to show.
_Avoid_: Library, source, share, mount

**Disabled storage config**:
A storage config an admin switched off: its memories stop showing to its owner and it is not crawled, but everything Anichron knew from it is kept, and enabling it brings it all back.
_Avoid_: Inactive storage config, paused storage config

**Stopping storage config**:
A storage config an admin disabled or removed while work on it was still running: its memories no longer show and no new work starts, and the change completes once the running work has ended.
_Avoid_: Draining, pending

**Crawl**:
One pass over a storage config that brings its memories up to date with the NAS: new and changed files are read, and files no longer found become missing. It runs on a schedule, or when an admin requests one.
_Avoid_: Ingestion, scan, sync, import. The UI says "Queue", never "Start", "Trigger" or "Run now".

**Missing**:
An asset whose file a complete crawl of its storage config did not find at its path.
_Avoid_: Gone, lost, deleted

**Soft-deleted**:
An asset hidden from every view because its file is missing, its path now holds other content, or it is a Live Photo's video whose photo now has another video; the asset and the user's stars, likes and hidden flag are kept so it can come back.
_Avoid_: Trashed, archived, deleted

**Auto-restore**:
A soft-deleted asset becoming visible again, with its interactions intact, because a crawl found its file at its path or its content elsewhere in the same storage config.
_Avoid_: Restore (alone), undelete, recover

**Purge**:
The owner permanently forgetting a soft-deleted asset, together with its stars, likes and hidden flag. The file in storage is never touched; if it turns up again, it comes back as a new asset.
_Avoid_: Hard delete, permanently delete, empty trash

**Overwritten**:
A file whose path now holds content that the same storage config already stores at another path, either as a copy of that file or because that file was moved there.
_Avoid_: Replaced, clobbered

**Superseded**:
A Live Photo's video whose photo now has another video. It stays soft-deleted even while its file is still in storage, because it is never a memory of its own.
_Avoid_: Replaced, orphaned video, let-go video

**Proxy**:
A smaller copy of a photo or video that Anichron makes to show it. The original in storage is never changed.
_Avoid_: Thumbnail (for every kind), cache

**Proxy disk**:
The disk that holds the proxies: the host side of the Worker's proxy folder, apart from storage, which Anichron only reads. When it is full, no new proxies can be made.
_Avoid_: Cache disk, proxy cache

**Reserve**:
The free space a Worker leaves on the proxy disk.
_Avoid_: Headroom, buffer, margin

**Short of space**:
The proxy disk has no more free than the reserve.
_Avoid_: Disk full, out of space

**Waiting for space**:
A new or changed file whose proxies were not made because they don't fit on the proxy disk above the reserve: the disk is short of space, or the file is a video too long for what is left. It is not a failure.
_Avoid_: Failed, skipped, deferred

**Library**:
The three lists of a user's memories kept out of their stories, as Settings shows them: Hidden, Removed (the soft-deleted ones) and Undated. Removed and Undated are marked new when something arrived in them since the user last opened that list.
_Avoid_: Back rooms, archive, trash

**Arrival**:
A memory entering its state through the Worker: added, given new content, auto-restored or soft-deleted. The user's own hide or unhide is never an arrival.
_Avoid_: Added, imported, new file

**Selection knob**:
The one shape that slides under what is chosen in a row of choices: the bottom bar's lit tab, and the theme switch's choice. Nothing else marks the choice.
_Avoid_: Highlight, indicator, pill

**Language** (of the UI):
The language the UI's text is shown in. A user may choose one for their account; until they do, it follows their browser, and English when no translation matches.
_Avoid_: Locale, UI locale, culture

**Glass**:
The user's setting for how clear or frosted the app's floating bars, buttons and toasts are, not its panels or the player; unset follows the default.
_Avoid_: Transparency, frost, blur setting

**Date format**:
How the UI writes dates and times, taken from the browser and never chosen, so it can differ from the Language.
_Avoid_: Locale, region, regional format

**Admin**:
A user trusted with account recovery and storage mapping, and so able to reach any library, whose own views show no media.
_Avoid_: Operator (the person who runs the host)

**Forced password change**:
The state of an account whose user can only change their password or sign out until the change succeeds. It is set with every temporary password.
_Avoid_: Must-change, password reset

**Temporary password**:
The password Anichron generates when an admin creates an account or resets its password, when it seeds the first admin, and on the operator's admin reset. Whoever sees it passes it on; it lets its user sign in only into a forced password change.
_Avoid_: Initial password, one-time password, generated password

**Disabled**:
An account an admin has switched off: its user cannot sign in, and every session it had ends. Its memories and storage configs are kept.
_Avoid_: Deactivated, suspended, banned

**Deleted user**:
An account an admin removed for good, together with its storage configs and everything Anichron knew about its photos and videos, stars, likes and hidden flags. The files on the NAS are never touched.
_Avoid_: Removed user, purged user

**Scheduled work item**:
A work item a Worker's scheduler enqueued because it was due. No one requested it, so the work queue shows it as scheduled.
_Avoid_: Automatic, system item

**Requested work item**:
A work item a user asked for, an admin or the owner of the assets a purge forgets. The work queue names the requester; a requester whose account is gone reads as scheduled.
_Avoid_: Manual item, triggered item

**Owner** (of a work item):
The user whose storage config a work item is scoped to. Work scoped to no storage config, such as maintenance and proxy sweeps, has no owner.
_Avoid_: Library owner, user (alone)

**Schedule**:
The periodic run of one kind of work: one per storage config for a crawl, burst detection or compact previews, one alone for token cleanup and work item retention. It is due once nothing of it is queued or running and its last run finished at least its interval ago.
_Avoid_: Cron job, timer

**Interval** (of a schedule):
How long after a schedule's last run finished it is due again, in whole hours, one per kind for every storage config. An admin changes it; nothing switches a schedule off.
_Avoid_: Period, frequency

**Running and up next**:
The work items queued or running: the work queue's group a Worker is running or can still claim. The API calls the group `Active`.
_Avoid_: Active (in the UI), pending, in progress

**Finished** (work item):
A work item that succeeded, failed or was cancelled. It never runs again; retention deletes it later.
_Avoid_: Done, completed, history

**Working** (Worker):
A running Worker with a claimed item whose lease holds. The work queue names that item and links to it.
_Avoid_: Busy, active

**Idle** (Worker):
A running Worker with no claimed item whose lease holds.
_Avoid_: Waiting, free

**Offline** (Worker):
A Worker whose presence lease has ended, by a graceful stop or by missing its beats. The work queue shows when it was last seen.
_Avoid_: Stopped, dead, not running

**Cancel grace**:
How long a cancelled work item may keep running before its Worker gives it up and restarts. The item then ends as an ordinary cancelled item.
_Avoid_: Timeout, kill delay, force end

**Browser floor**:
The lowest version of each supported browser, which the UI must fully support.
_Avoid_: Minimum browser, oldest browser

**Verification**:
Judging a change's code by the repository's automated checks, on this machine or one it names. What only a person can see is a hands-on check.
_Avoid_: Check run, validation, local CI

**Hands-on check**:
One thing to look at by hand on a real device, which the automated suites cannot check.
_Avoid_: Manual test, QA step, device check

**Area** (of hands-on checks):
A group of hands-on checks with one state to start in, and the testbed setup and reset they need.
_Avoid_: Section, suite

**Step** (of hands-on checks):
One action done once, and the hands-on checks that look at what it does.
_Avoid_: Task, instruction

**Condition** (of a device):
A state of the device that some hands-on checks need beyond their area's start, such as Reduce Motion or a slow link.
_Avoid_: Mode, setting, precondition

**Pass** (of a condition):
The part of a run that asks the hands-on checks of one condition together, over every area.
_Avoid_: Round, phase

**Run** (hands-on):
One walk through the hands-on checks on one device, in one scope, over every area or the picked ones. It can stop and resume, or be abandoned: ended early, counting only for what it answered.
_Avoid_: Session, test run

**Baseline** (of the testbed):
The state a hands-on run starts from: nothing hidden, no day seen, default settings, and every scenario undone. Reaching it keeps the database and every sign-in.
_Avoid_: Reset, clean slate

**Report** (hands-on):
A run's results: each answer, with the build, the device and the knobs it was answered under.
_Avoid_: Log, results file

**Finding** (hands-on):
What is wrong at a check, or anywhere in its area, in one line. Whether it is a failure or a change request is settled after the run.
_Avoid_: Issue, note, remark

**Blocking check**:
A hands-on check that must pass on every device before the beta is tagged.
_Avoid_: Critical check, must-have

**Fast mode**:
The testbed with shortened lifetimes, such as the access token's, so a check need not wait out the real ones.
_Avoid_: Test mode, debug mode, short mode

**Odd-shape day**:
The one testbed month-day each month on which every year's background photo has an unconventional shape, such as a panorama or a scrollshot.
_Avoid_: Panorama day, special day, weird-ratio day

**Definition of Done**:
The rows a PR must meet before it lands, each a trigger, an obligation and where the rule lives. Its gated rows block landing; its Standards are conventions the code review applies without blocking.
_Avoid_: Checklist, acceptance criteria, PR template

**Delta review**:
A `dod-reviewer` run after its first one, on only what changed since the reviewed sha: a fix commit or a hand-resolved merge. It decides again the rows that change triggers and carries the rest.
_Avoid_: Re-review, partial review

**Ruling**:
The maintainer's decision on a Definition of Done verdict the reviewer upheld, recorded as a `## Ruling` PR comment. It turns the rows it names into `DONE` on that PR only, and says whether the rule is wrong or the PR is a one-off.
_Avoid_: Override, exception

**Pinned state**:
An interaction state (focused, hovered, pressed) a component is told to show without the input that would cause it. Only the design page pins.
_Avoid_: Forced state, fake state, mock state

**Wall-clock timeout**:
A UI mutant StrykerJS recorded as `Timeout` for any reason but the hit limit's: its time budget ran out, which says nothing about whether a test would fail. It is re-run once at the end of its run; one that times out again is not detected.
_Avoid_: Timeout kill, slow kill

**Errored mutant**:
A mutant whose run ended in an error rather than a test result (Stryker's `RuntimeError`; in the backend, a crashed test host). It may be a detection or a broken run, so the mutation gate refuses it, naming it. The backend retests it once, alone, in the same run, and one that errors again fails its project's run; in the UI a later run re-tests it instead of reusing it.
_Avoid_: Crashed kill, runtime kill

**Red baseline**:
The results of a master push's full UI sweep, or of a push's run that started from a red baseline, that left a mutant undetected. Only a later master push starts from it; no pull request or local run does.
_Avoid_: Failed baseline, partial baseline

**Weekly-only project**:
A mutation target that only the weekly full run and a sweep someone asks for mutate; a change to it starts no mutation run. Only a project that does not ship may be one.
_Avoid_: Ungated project, excluded project

**Mutation retest**:
A local backend mutation run over only the files in which an earlier run left a mutant undetected, the source files changed since and those whose kills a changed test support file can weaken. It is not the scoped run it rests on, and its result names what it left out. An errored mutant's retest is another thing: it is part of the run that found it.
_Avoid_: Rerun, incremental run, partial run

**Killer set**:
The test files one detected backend mutant of a recorded run depends on: those that killed it, or any one that covers it when it timed out. A source file's distinct sets tell which changed test support files can weaken its kills. The UI's hinted killer is another thing: one test, tried first.
_Avoid_: Killers, killing tests

**Hinted killer**:
The test that first killed a UI mutant in the baseline a run starts from. The mutant runs it alone first, and its other covering tests only when it does not kill.
_Avoid_: Recorded killer, killer hint

**Hit-limit timeout**:
A UI mutant StrykerJS recorded as `Timeout` because it reached the hit limit (`Hit limit reached …`): a loop the mutant made. It counts as a kill.
_Avoid_: Infinite-loop kill, hang

**Kept worker**:
A test worker that outlives one UI mutant run and serves the next, with its module graph loaded.
_Avoid_: Warm worker, reused thread

**Hot-swappable mutant run**:
A UI mutant run whose mutant is activated at runtime and that has a test filter, so StrykerJS asks for no reload and it can use a kept worker.
_Avoid_: Warm run, fast run

**Release record**:
The issue that keeps one release's answers: its version, its commit, how each check went and why one was overridden. Open, the release is still under way; closed, it is out or given up.
_Avoid_: Release issue, checklist, release ticket

**Stack check**:
The maintainer's look at a release's images, run as a self-hoster runs them in a stack made for that look, before the release is tagged.
_Avoid_: Smoke test, stack test

**Upgrade note**:
What a self-hoster must do or change to upgrade to a release, above its generated notes. A release that asks nothing has none.
_Avoid_: Migration guide, breaking changes
