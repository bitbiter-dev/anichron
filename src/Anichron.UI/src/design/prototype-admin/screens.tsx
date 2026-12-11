// PROTOTYPE, throwaway: every Admin screen in variants A, B and C. See prototype.ts.
import { Plus } from 'lucide-react';
import { useState } from 'react';
import { Button } from '../../shared/ui/Button';
import { Switch } from '../../shared/ui/Switch';
import { TextField } from '../../shared/ui/TextField';
import { Band, Dot, folderParts, Heading, Pair, RowLink, ShareBar, Status } from './parts';
import {
  count,
  type Folder,
  folderMarks,
  folders,
  folderTone,
  go,
  headline,
  libraryWords,
  type Item,
  needsFirst,
  needyFolder,
  ownersOf,
  type Person,
  plural,
  type Schedule,
  type Screen,
  sectionSummaries,
  selectedUser,
  shortPath,
  subline,
  type Tone,
  userSentence,
  userTone,
  type VariantKey,
  type Worker,
  workSentence,
  type World,
} from './prototype';

interface Props {
  w: World;
  variant: VariantKey;
}

function Nothing() {
  return null;
}

function Sentence({ children }: { children: string }) {
  return <p className="text-title font-bold tracking-tight text-balance">{children}</p>;
}

// ---------- Hub ----------

export function Hub({ w, variant }: Props) {
  const Top = hubTops[variant];
  return (
    <>
      <Top w={w} variant={variant} />
      <Sections w={w} variant={variant} />
    </>
  );
}

const hubTops = { A: Nothing, B: StatusHead, C: LibraryHead };

function StatusHead({ w }: Props) {
  return (
    <>
      <div className="flex flex-col gap-2 pt-2">
        <h1 className="headline font-bold tracking-tight text-balance">{headline(w)}</h1>
        <p className="text-fg-muted">{subline(w)}</p>
      </div>
      <Concerns w={w} variant="B" />
    </>
  );
}

function Concerns({ w }: Props) {
  if (w.concerns.length === 0) return null;
  return (
    <Band className="needs">
      {w.concerns.map((c) => (
        <RowLink
          key={c.text}
          to={c.screen}
          tone="bad"
          title={
            <span className="flex items-center gap-2">
              <Dot tone="bad" />
              {c.text}
            </span>
          }
          detail={<span className="ps-4">{c.detail}</span>}
        />
      ))}
    </Band>
  );
}

function LibraryHead({ w }: Props) {
  const words = libraryWords(w.total);
  return (
    <>
      <div className="flex flex-col gap-1 pt-2">
        <p className="text-title font-bold tracking-tight tabular-nums">{words.big}</p>
        <p className="text-fg-muted">{words.small}</p>
      </div>
      <Band>
        {w.people.map((p) => (
          <PersonShare key={p.name} p={p} total={w.total} />
        ))}
      </Band>
      <WorkerMarks workers={w.workers} />
    </>
  );
}

function PersonShare({ p, total }: { p: Person; total: number }) {
  return (
    <div className="flex flex-col gap-1.5 px-4 py-2.5">
      <span className="flex items-baseline justify-between gap-3">
        <span className="font-semibold">{p.name}</span>
        <span className="text-small text-fg-muted tabular-nums">{count(p.count)}</span>
      </span>
      <ShareBar parts={folderParts(p.folders)} whole={total} />
    </div>
  );
}

function WorkerMarks({ workers }: { workers: Worker[] }) {
  if (workers.length === 0) return null;
  return (
    <ul className="no-scrollbar -mx-4 flex gap-2 overflow-x-auto px-4">
      {workers.map((wk) => (
        <li
          key={wk.name}
          data-tone={wk.tone}
          className="mark-chip flex shrink-0 flex-col gap-0.5 rounded-field px-3 py-2"
        >
          <span className="flex items-center gap-1.5 text-small font-semibold">
            <Dot tone={wk.tone} />
            {wk.name}
          </span>
          <span className="ps-3.5 text-small text-fg-muted">{wk.state}</span>
        </li>
      ))}
    </ul>
  );
}

function Sections({ w, variant }: Props) {
  const s = sectionSummaries(w);
  const End = sectionEnds[variant];
  return (
    <Band>
      <RowLink to="users" title="Users" end={<End {...s.users} />} />
      <RowLink to="storage" title="Storage" end={<End {...s.storage} />} />
      <RowLink to="work" title="Work items" end={<End {...s.work} />} />
    </Band>
  );
}

function StatusEnd({ text, tone }: { text: string; tone: Tone }) {
  return <Status tone={tone}>{text}</Status>;
}

function PlainEnd({ text }: { text: string; tone: Tone }) {
  return <span className="tabular-nums">{text}</span>;
}

const sectionEnds = { A: StatusEnd, B: PlainEnd, C: PlainEnd };

// ---------- Users ----------

export function Users({ w, variant }: Props) {
  const Top = usersTops[variant];
  const Row = userRows[variant];
  const rows = needsFirst(
    w.people.map((p) => ({ p, tone: userTone(p) })),
    variant,
  );
  return (
    <>
      <Top w={w} variant={variant} />
      <Band>
        {rows.map(({ p }) => (
          <Row key={p.name} p={p} total={w.total} />
        ))}
      </Band>
      <CreateButton text="Create user" to="new user" />
    </>
  );
}

function UsersSentence({ w }: Props) {
  const disabled = w.people.filter(({ disabled }) => disabled).length;
  const tail = disabled ? `, ${String(disabled)} disabled.` : '.';
  return <Sentence>{`${plural(w.people.length, 'person', 'people')}${tail}`}</Sentence>;
}

const usersTops = { A: Nothing, B: UsersSentence, C: Nothing };

function Marks({ marks }: { marks: string[] }) {
  return <span className="text-small font-normal text-fg-muted">{marks.join(', ')}</span>;
}

function NameLine({ p }: { p: Person }) {
  return (
    <span className="flex items-baseline gap-2">
      {p.name}
      <Marks marks={p.marks} />
    </span>
  );
}

function PlainUserRow({ p }: { p: Person; total: number }) {
  return (
    <RowLink
      to="user"
      title={<NameLine p={p} />}
      detail={p.email}
      end={plural(p.folders.length, 'folder', 'folders')}
    />
  );
}

function NeedsUserRow({ p }: { p: Person; total: number }) {
  const tone = userTone(p);
  return (
    <RowLink
      to="user"
      title={<NameLine p={p} />}
      detail={p.email}
      end={tone === 'bad' ? <Status tone="bad">Folder not crawled</Status> : undefined}
    />
  );
}

function ShareUserRow({ p, total }: { p: Person; total: number }) {
  return (
    <RowLink
      to="user"
      title={<NameLine p={p} />}
      detail={
        <span className="flex flex-col gap-1.5 pt-1.5">
          <ShareBar parts={folderParts(p.folders)} whole={total} />
          <span className="tabular-nums">
            {plural(p.count, 'photo or video', 'photos and videos')}
          </span>
        </span>
      }
    />
  );
}

const userRows = { A: PlainUserRow, B: NeedsUserRow, C: ShareUserRow };

function CreateButton({ text, to }: { text: string; to?: Screen }) {
  return (
    <div className="flex justify-end">
      <Button
        onPress={() => {
          go(to)({ preventDefault: () => undefined });
        }}
      >
        <Plus aria-hidden className="-ms-2 me-1 size-5" />
        {text}
      </Button>
    </div>
  );
}

// ---------- A user ----------

export function User({ w, variant }: Props) {
  const p = selectedUser(w);
  const Top = userTops[variant];
  return (
    <>
      <Top p={p} />
      <Band>
        <RowLink
          to="storage"
          title="Storage folders"
          end={plural(p.folders.length, 'folder', 'folders')}
        />
      </Band>
      <Changes p={p} />
    </>
  );
}

function DetailsTop({ p }: { p: Person }) {
  return (
    <Band>
      <dl>
        <Pair term="Username">{p.name}</Pair>
        <Pair term="Email">{p.email}</Pair>
        <Pair term="Storage">{plural(p.folders.length, 'folder', 'folders')}</Pair>
        <Pair term="Photos and videos">{count(p.count)}</Pair>
      </dl>
    </Band>
  );
}

function SentenceTop({ p }: { p: Person }) {
  return (
    <div className="flex flex-col gap-1 pt-2">
      <h1 className="headline font-bold tracking-tight">{p.name}</h1>
      <p className="text-fg-muted">{p.email}</p>
      <p className="mt-2">{userSentence(p)}</p>
      <NeedyLine text={needyFolder(p)} />
    </div>
  );
}

function NeedyLine({ text }: { text: string | undefined }) {
  if (!text) return null;
  return <Status tone="bad">{text}</Status>;
}

function ShapeTop({ p }: { p: Person }) {
  return (
    <>
      <div className="flex flex-col gap-1 pt-2">
        <h1 className="text-title font-bold">{p.name}</h1>
        <p className="text-fg-muted">{p.email}</p>
      </div>
      <Band>
        <div className="px-4 pt-3 pb-1">
          <ShareBar parts={folderParts(p.folders)} whole={p.count} />
        </div>
        {p.folders.map((f) => (
          <FolderLine key={f.path} f={f} />
        ))}
      </Band>
    </>
  );
}

function FolderLine({ f }: { f: Folder }) {
  return (
    <div className="flex items-baseline justify-between gap-3 px-4 py-2">
      <span className="min-w-0 truncate">{shortPath(f.path)}</span>
      <FolderCount f={f} />
    </div>
  );
}

function FolderCount({ f }: { f: Folder }) {
  const [mark] = folderMarks(f);
  if (mark) return <Status tone={folderTone(f)}>{mark}</Status>;
  return <span className="text-small text-fg-muted tabular-nums">{count(f.count)}</span>;
}

const userTops = { A: DetailsTop, B: SentenceTop, C: ShapeTop };

function Changes({ p }: { p: Person }) {
  const [admin, setAdmin] = useState(p.marks.includes('Admin'));
  const [disabled, setDisabled] = useState(p.disabled);
  return (
    <>
      <Band>
        <Switch isSelected={admin} onChange={setAdmin}>
          Admin
        </Switch>
        <Switch isSelected={disabled} onChange={setDisabled}>
          Disabled
        </Switch>
      </Band>
      <Band className="items-stretch">
        <Button variant="secondary">Reset password</Button>
        <Button variant="danger">Delete user</Button>
      </Band>
    </>
  );
}

// ---------- A new user ----------

export function NewUser({ variant }: Props) {
  const Top = newUserTops[variant];
  return (
    <>
      <Top />
      <Band className="gap-4 px-4 py-4">
        <TextField label="Username" description="Usernames are stored in lowercase." />
        <TextField label="Email" type="email" />
      </Band>
      <p className="text-small text-fg-muted">
        They choose their own password the first time they sign in.
      </p>
      <div className="flex justify-end">
        <Button>Create</Button>
      </div>
    </>
  );
}

function NewUserSentence() {
  return <Sentence>Who joins the library?</Sentence>;
}

const newUserTops = { A: Nothing, B: NewUserSentence, C: Nothing };

// ---------- Storage ----------

export function Storage({ w, variant }: Props) {
  const Top = storageTops[variant];
  const Group = storageGroups[variant];
  return (
    <>
      <Top w={w} variant={variant} />
      {folders(w).length === 0 && <p className="text-fg-muted">No storage folder yet.</p>}
      {ownersOf(w).map((p) => (
        <Group key={p.name} p={p} />
      ))}
      <CreateButton text="Add folder" />
    </>
  );
}

function StorageSentence({ w }: Props) {
  const all = folders(w);
  const unserved = all.filter(({ unserved }) => unserved).length;
  const tail = unserved ? `, ${String(unserved)} not crawled.` : '.';
  return (
    <>
      <Sentence>{`${plural(all.length, 'folder', 'folders')}${tail}`}</Sentence>
      <NeedyFolders w={w} variant="B" />
    </>
  );
}

function NeedyFolders({ w }: Props) {
  const needy = folders(w).filter((f) => folderTone(f) === 'bad');
  if (needy.length === 0) return null;
  return (
    <Band className="needs">
      {needy.map((f) => (
        <FolderRow key={f.path} f={f} />
      ))}
    </Band>
  );
}

const storageTops = { A: Nothing, B: StorageSentence, C: Nothing };

function PlainGroup({ p }: { p: Person }) {
  return (
    <section className="flex flex-col gap-2">
      <Heading>{p.name}</Heading>
      <Band>
        {p.folders.map((f) => (
          <FolderRow key={f.path} f={f} />
        ))}
      </Band>
    </section>
  );
}

function CalmGroup({ p }: { p: Person }) {
  const calm = p.folders.filter((f) => folderTone(f) !== 'bad');
  if (calm.length === 0) return null;
  return <PlainGroup p={{ ...p, folders: calm }} />;
}

function ShapeGroup({ p }: { p: Person }) {
  return (
    <section className="flex flex-col gap-2">
      <span className="mt-2 flex items-baseline justify-between gap-3">
        <h2 className="font-semibold">{p.name}</h2>
        <span className="text-small text-fg-muted tabular-nums">{count(p.count)}</span>
      </span>
      <ShareBar parts={folderParts(p.folders)} whole={p.count} />
      <Band>
        {p.folders.map((f) => (
          <FolderRow key={f.path} f={f} />
        ))}
      </Band>
    </section>
  );
}

const storageGroups = { A: PlainGroup, B: CalmGroup, C: ShapeGroup };

function FolderRow({ f }: { f: Folder }) {
  return (
    <div className="flex flex-col gap-1 px-4 py-3">
      <span className="font-semibold break-all">{f.path}</span>
      <span className="flex items-center justify-between gap-3">
        <FolderCount f={f} />
        <span className="-me-4 flex">
          <Button variant="secondary" className="px-4">
            {f.disabled ? 'Enable' : 'Disable'}
          </Button>
          <Button variant="danger" className="px-4">
            Remove
          </Button>
        </span>
      </span>
    </div>
  );
}

// ---------- Work items ----------

export function Work({ w, variant }: Props) {
  const Top = workTops[variant];
  const Workers = workerViews[variant];
  return (
    <>
      <Top w={w} variant={variant} />
      <div className="-mt-3 -mb-2 flex justify-end">
        <Button variant="secondary" className="-me-4">
          Queue work
        </Button>
      </div>
      <Workers workers={w.workers} variant={variant} />
      <Items title="Active" items={w.active} empty="Nothing is running." variant={variant} />
      <Schedules schedules={w.schedules} />
      <Items title="Finished" items={w.finished} empty="Nothing has run yet." variant={variant} />
    </>
  );
}

function WorkSentence({ w }: Props) {
  return <Sentence>{workSentence(w)}</Sentence>;
}

const workTops = { A: Nothing, B: WorkSentence, C: Nothing };

function WorkerRows({ workers, variant }: { workers: Worker[]; variant: VariantKey }) {
  return (
    <section className="flex flex-col gap-2">
      <Heading>Workers</Heading>
      <WorkerBand workers={needsFirst(workers, variant)} />
    </section>
  );
}

function WorkerBand({ workers }: { workers: Worker[] }) {
  if (workers.length === 0) return <p className="text-fg-muted">No Worker has reported yet.</p>;
  return (
    <Band>
      {workers.map((wk) => (
        <div key={wk.name} className="flex items-center justify-between gap-3 px-4 py-3">
          <span className="flex min-w-0 flex-col">
            <span className="truncate font-semibold">{wk.name}</span>
            <span className="truncate text-small text-fg-muted">
              {wk.detail}. Serves {wk.serves}.
            </span>
          </span>
          <Status tone={wk.tone}>{wk.state}</Status>
        </div>
      ))}
    </Band>
  );
}

function WorkerChips({ workers }: { workers: Worker[]; variant: VariantKey }) {
  return (
    <section className="flex flex-col gap-2">
      <Heading>Workers</Heading>
      {workers.length === 0 && <p className="text-fg-muted">No Worker has reported yet.</p>}
      <WorkerMarks workers={workers} />
    </section>
  );
}

const workerViews = { A: WorkerRows, B: WorkerRows, C: WorkerChips };

interface ItemsProps {
  title: string;
  items: Item[];
  empty: string;
  variant: VariantKey;
}

function Items({ title, items, empty, variant }: ItemsProps) {
  return (
    <section className="flex flex-col gap-2">
      <Heading>{title}</Heading>
      {items.length === 0 && <p className="text-fg-muted">{empty}</p>}
      <ItemBand items={needsFirst(items, variant)} />
    </section>
  );
}

function ItemBand({ items }: { items: Item[] }) {
  if (items.length === 0) return null;
  return (
    <Band>
      {items.map((item) => (
        <ItemRow key={item.id} item={item} />
      ))}
    </Band>
  );
}

function ItemRow({ item }: { item: Item }) {
  return (
    <div className="flex flex-col gap-1.5 px-4 py-3">
      <span className="flex items-center justify-between gap-3">
        <span className="font-semibold">
          {item.kind} <span className="font-normal text-fg-muted">for {item.owner}</span>
        </span>
        <Status tone={item.tone}>{item.status}</Status>
      </span>
      {item.progress !== undefined && <Progress value={item.progress} />}
      <span data-tone={item.tone} className="summary text-small">
        {item.summary}
      </span>
      <span className="text-small text-fg-muted">{item.when}</span>
    </div>
  );
}

function Progress({ value }: { value: number }) {
  return (
    <span aria-hidden className="share block h-1.5 overflow-hidden rounded-full">
      <span
        className="share-part block h-full rounded-full"
        style={{ width: `${String(value * 100)}%` }}
      />
    </span>
  );
}

function Schedules({ schedules }: { schedules: Schedule[] }) {
  return (
    <section className="flex flex-col gap-2">
      <Heading>Schedules</Heading>
      <Band>
        {schedules.map((s) => (
          <div key={s.kind} className="flex flex-col px-4 py-3">
            <span className="flex items-baseline justify-between gap-3">
              <span className="font-semibold">{s.kind}</span>
              <span className="text-small text-fg-muted">{s.every}</span>
            </span>
            <ScheduleLast s={s} />
          </div>
        ))}
      </Band>
    </section>
  );
}

function ScheduleLast({ s }: { s: Schedule }) {
  if (s.warn) return <Status tone="bad">{s.last}</Status>;
  return <span className="text-small text-fg-muted">{s.last}</span>;
}
