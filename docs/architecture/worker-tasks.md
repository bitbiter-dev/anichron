# Worker tasks

Every task the Worker does: what queues it, who does the work, what it reads and makes, and where a new one fits. A task is a work item of one `WorkKind`. Code: `WorkerServiceCollectionExtensions` registers every task and step. Their details: [work-queue.md](work-queue.md) and [ingestion.md](ingestion.md).

The diagrams name the kinds and a crawl's steps on purpose, although the code holds both. A new kind ([work-queue.md](work-queue.md), "Adding a kind") or a changed step is drawn here too.

## Reading the diagrams

| Sign | Meaning |
|---|---|
| Blue | An external library or tool does the work, named in italics |
| Grey | Our own code does the work |
| Dashed green, ＋ | A place to add something |
| reads → makes | What a task takes in, and what it leaves behind |
| 🕓 | Its schedule queues it |
| 👤 | An admin queues it |
| 🙂 | The assets' owner queues it |
| 📁 | An admin adding or enabling a storage config queues it |

## Overview

Two rules limit a new task:

- **One task per storage config at a time,** across all Workers. A Worker also runs one task at a time, so a long one holds up everything else it serves.
- **Tasks pass on ids, never data.** A task reads what earlier ones stored.

```mermaid
---
config:
  flowchart:
    wrappingWidth: 400
---
flowchart TB
  subgraph machinery["How every task runs"]
    direction LR
    trigger["<b>Trigger</b><br/>🕓 👤 🙂 📁"] --> queue["<b>Work queue</b><br/><i>PostgreSQL</i>"] --> worker["<b>Worker</b><br/>one task per<br/>config at a time"]
  end
  subgraph perconfig["For each storage config"]
    direction LR
    crawl["<b>Crawl</b><br/>originals<br/>→ assets, proxies<br/><i>libraries: see below</i><br/>🕓 👤 📁"]
    burst["<b>Burst detection</b><br/>thumbnails, originals<br/>→ bursts<br/><i>OpenCvSharp5</i><br/><i>MetadataExtractor</i><br/>🕓 👤"]
    compact["<b>Compact previews</b><br/>full previews<br/>→ JPEG XL previews<br/><i>Magick.NET</i><br/>🕓 👤"]
    addfollow["＋ <b>Follow-up task</b><br/>stored results<br/>→ something new"]
    crawl -->|after every crawl| burst
    crawl -->|if anything was ingested| compact
    crawl -.-> addfollow
  end
  subgraph request["Only on request"]
    direction LR
    sweep["<b>Proxy sweep</b><br/>proxy folder<br/>→ list of orphans<br/><i>our code</i><br/>👤"]
    deletion["<b>Proxy deletion</b><br/>chosen orphans<br/>→ files deleted<br/><i>our code</i><br/>👤"]
    purge["<b>Purge</b><br/>soft-deleted assets<br/>→ forgotten for good<br/><i>our code</i><br/>🙂"]
    addrequest["＋ <b>Requested task</b><br/>a person decides when"]
    sweep -->|admin reviews the list| deletion
    purge ~~~ addrequest
  end
  subgraph house["Housekeeping"]
    direction LR
    token["<b>Token cleanup</b><br/>expired tokens<br/>→ rows deleted<br/><i>our code</i><br/>🕓"]
    retention["<b>Work item retention</b><br/>old finished items,<br/>Workers long offline<br/>→ rows deleted<br/><i>our code</i><br/>🕓"]
    addschedule["＋ <b>Scheduled task</b><br/>nobody waits for it"]
    token ~~~ retention ~~~ addschedule
  end
  machinery ~~~ perconfig ~~~ request ~~~ house
  classDef lib fill:#3b82f61f,stroke:#3b82f6
  classDef own fill:#6b72801f,stroke:#6b7280
  classDef add fill:transparent,stroke:#10b981,stroke-dasharray:5 4
  classDef lane fill:transparent,stroke:#8b949e55
  class crawl,burst,compact lib
  class trigger,queue,worker,sweep,deletion,purge,token,retention own
  class addfollow,addrequest,addschedule add
  class machinery,perconfig,request,house lane
```

Compact previews also queue themselves, a chunk at a time, until the storage config is done.

## Inside a crawl

The steps for one item, in `IngestionOrder`. Each step adds to one record that travels with the item (`IngestionContext`). An arrow's label is what was added there; the next step need not use it.

```mermaid
---
config:
  flowchart:
    wrappingWidth: 400
---
flowchart TB
  walk["<b>Walk the folders</b><br/><i>our code</i>"]
  subgraph item["For each item"]
    hash["<b>Hash</b><br/><i>System.IO.Hashing</i>"]
    classify{{"<b>Classify</b><br/><i>our code</i>"}}
    meta["<b>Metadata</b><br/><i>MetadataExtractor</i>"]
    pictures["<b>Pictures</b><br/><i>Magick.NET</i><br/><i>Blurhash.Core</i><br/>a video's frame:<br/><i>ffmpeg, ffprobe</i>"]
    video["<b>Web video</b><br/>standalone videos only<br/><i>ffmpeg, ffprobe</i><br/>on QuickSync, NVENC or CPU"]
    addstep["＋ <b>Step per file</b><br/>needs the original"]
    save["<b>Save</b><br/><i>our code, GeoTimeZone</i><br/>a Live Photo's web video:<br/><i>ffmpeg, ffprobe</i> as above"]
    hash -->|content hash| classify
    classify -->|new or changed| meta
    meta -->|capture date, position,<br/>size, camera| pictures
    pictures -->|thumbnail, full preview,<br/>BlurHash| video
    video -->|web video| save
    meta -.-> addstep -.-> save
    classify -->|known| save
  end
  finish["<b>Finish the crawl</b><br/><i>our code</i>"]
  followup(["Follow-up tasks"])
  walk -->|photo, video or Live Photo| hash
  save -->|asset, metadata<br/>and proxy rows| finish
  finish -->|missing assets soft-deleted,<br/>duplicates reported| followup
  classDef lib fill:#3b82f61f,stroke:#3b82f6
  classDef own fill:#6b72801f,stroke:#6b7280
  classDef add fill:transparent,stroke:#10b981,stroke-dasharray:5 4
  classDef lane fill:transparent,stroke:#8b949e55
  class hash,meta,pictures,video,save lib
  class walk,classify,finish,followup own
  class addstep add
  class item lane
```

When both halves of a Live Photo were edited, Classify already makes the new web video (`KnownFileReconciler`).

## Where a new task fits

| Place | Choose it when | Cost | Example |
|---|---|---|---|
| Step per file | It needs the original | Slows the crawl of every new or changed item, and never reaches items already ingested | Pictures |
| Follow-up task | It needs only stored results, or must also reach items already ingested | Its result appears after the crawl, not with it | Compact previews |
| Scheduled task | Nobody waits for it, and no crawl starts it | Its result waits for the next run | Token cleanup |
| Requested task | A person has to decide | Nothing happens until someone asks, and it needs an endpoint and a screen | Proxy sweep |

A step per file is an `IIngestionMiddleware` with its place in `IngestionOrder`. The other three are each a new kind ([work-queue.md](work-queue.md), "Adding a kind").
