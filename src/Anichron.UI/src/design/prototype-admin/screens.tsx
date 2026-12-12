// PROTOTYPE, throwaway: every Admin screen in C. See prototype.ts.
import { KeyRound, Plus, Trash2 } from 'lucide-react';
import { type ReactNode, useState } from 'react';
import { Button } from '../../shared/ui/Button';
import { Switch } from '../../shared/ui/Switch';
import {
  Band,
  Dot,
  folderParts,
  Group,
  NothingYet,
  Pill,
  RowLink,
  ShareBar,
  Status,
  TitleLine,
} from './parts';
import {
  about,
  count,
  type Folder,
  folderMark,
  folders,
  folderTone,
  go,
  type Headline,
  type Item,
  libraryLine,
  ownersOf,
  type Person,
  plural,
  type Schedule,
  type Screen,
  sectionSummaries,
  selectedUser,
  shortPath,
  statusLine,
  storageTitleCount,
  type Tone,
  type Worker,
  type World,
} from './prototype';

interface Props {
  w: World;
  headline: Headline;
}

// ---------- Admin ----------

export function Hub({ w, headline }: Props) {
  const Top = hubTops[headline];
  return (
    <>
      <h1 className="sr-only">Admin</h1>
      <Top w={w} headline={headline} />
      <WorkerMarks workers={w.workers} />
      <Sections w={w} />
    </>
  );
}

function Greeting({ children }: { children: string }) {
  return (
    <p aria-hidden className="greeting font-bold tracking-tight">
      {children}
    </p>
  );
}

function LibraryTop({ w }: Props) {
  return (
    <>
      <Greeting>{libraryLine(w.total)}</Greeting>
      <Group>
        <People w={w} />
      </Group>
    </>
  );
}

function StatusTop({ w }: Props) {
  return (
    <>
      <Greeting>{statusLine(w)}</Greeting>
      <Concerns w={w} headline="status" />
      <Group heading="Library" end={libraryLine(w.total)}>
        <People w={w} />
      </Group>
    </>
  );
}

const hubTops = { library: LibraryTop, status: StatusTop };

function People({ w }: { w: World }) {
  return w.people.map((p) => (
    <RowLink
      key={p.name}
      to="user"
      title={
        <span className="flex items-baseline justify-between gap-3">
          {p.name}
          <span className="text-small font-normal text-fg-muted tabular-nums">
            {count(p.count)}
          </span>
        </span>
      }
      detail={
        <span className="block pt-1.5">
          <ShareBar parts={folderParts(p.folders)} whole={w.total} />
        </span>
      }
    />
  ));
}

function Concerns({ w }: Props) {
  if (w.concerns.length === 0) return null;
  return (
    <Band className="needs">
      {w.concerns.map((c) => (
        <RowLink
          key={c.text}
          to={c.screen}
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

function WorkerMarks({ workers }: { workers: Worker[] }) {
  if (workers.length === 0) return null;
  return (
    <ul className="no-scrollbar -mx-4 -my-2 flex gap-2 overflow-x-auto px-4 py-2">
      {workers.map((wk) => (
        <li key={wk.name} className="shrink-0 whitespace-nowrap">
          <a
            href="#worker"
            onClick={go('work')}
            className="glassy-chip flex shrink-0 flex-col gap-0.5 rounded-card px-3 py-2 outline-none focus-visible:focus-ring"
          >
            <span className="flex items-center gap-1.5 text-small font-semibold">
              <Dot tone={wk.tone} />
              {wk.name}
            </span>
            <span data-tone={wk.tone} className="status ps-3.5 text-small text-fg-muted">
              {wk.state}
            </span>
          </a>
        </li>
      ))}
    </ul>
  );
}

function Sections({ w }: { w: World }) {
  const s = sectionSummaries(w);
  return (
    <Group>
      <RowLink to="users" title="Users" end={<End {...s.users} />} />
      <RowLink to="storage" title="Storage" end={<End {...s.storage} />} />
      <RowLink to="work" title="Work items" end={<End {...s.work} />} />
    </Group>
  );
}

function End({ text, tone }: { text: string; tone: Tone }) {
  return (
    <span data-tone={tone} className="status tabular-nums">
      {text}
    </span>
  );
}

// ---------- Users ----------

export function Users({ w }: Props) {
  return (
    <>
      <TitleLine title="Users" about={about.users} count={count(w.people.length)} />
      <Group>
        {w.people.map((p) => (
          <UserRow key={p.name} p={p} total={w.total} />
        ))}
      </Group>
      <CreateButton text="Create user" to="new user" />
    </>
  );
}

function NameLine({ p }: { p: Person }) {
  return (
    <span className="flex items-baseline gap-2">
      {p.name}
      <span className="text-small font-normal text-fg-muted">{p.marks.join(', ')}</span>
    </span>
  );
}

function UserRow({ p, total }: { p: Person; total: number }) {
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

function CreateButton({ text, to }: { text: string; to?: Screen }) {
  return (
    <div className="flex justify-center">
      <Button
        onPress={() => {
          go(to)();
        }}
      >
        <Plus aria-hidden className="-ms-2 me-1 size-5" />
        {text}
      </Button>
    </div>
  );
}

// ---------- A user ----------

export function User({ w }: Props) {
  const p = selectedUser(w);
  return (
    <>
      <div className="flex flex-col gap-1">
        <TitleLine title={p.name} count={count(p.count)} />
        <p className="text-fg-muted">
          {p.email}
          <Marks marks={p.marks} />
        </p>
      </div>
      <UserFolders p={p} />
      <Changes p={p} />
    </>
  );
}

function Marks({ marks }: { marks: string[] }) {
  if (marks.length === 0) return null;
  return <span>{`. ${marks.join(', ')}`}</span>;
}

function UserFolders({ p }: { p: Person }) {
  return (
    <Group>
      <FolderShares folders={p.folders} whole={p.count} />
      <RowLink
        to="storage"
        title="Storage folders"
        end={plural(p.folders.length, 'folder', 'folders')}
      />
    </Group>
  );
}

function FolderShares({ folders: list, whole }: { folders: Folder[]; whole: number }) {
  if (list.length === 0) return null;
  return (
    <div className="flex flex-col gap-2 px-4 pt-3 pb-1">
      <ShareBar parts={folderParts(list)} whole={whole} />
      {list.map((f) => (
        <span key={f.path} className="flex items-baseline justify-between gap-3">
          <span className="min-w-0 truncate">{shortPath(f.path)}</span>
          <FolderCount f={f} />
        </span>
      ))}
    </div>
  );
}

function FolderCount({ f }: { f: Folder }) {
  const mark = folderMark(f);
  if (mark) return <Status tone={folderTone(f)}>{mark}</Status>;
  return <span className="text-small text-fg-muted tabular-nums">{count(f.count)}</span>;
}

function Changes({ p }: { p: Person }) {
  const [admin, setAdmin] = useState(p.marks.includes('Admin'));
  const [disabled, setDisabled] = useState(p.disabled);
  return (
    <>
      <Group>
        <Switch isSelected={admin} onChange={setAdmin}>
          Admin
        </Switch>
        <Switch isSelected={disabled} onChange={setDisabled}>
          Disabled
        </Switch>
      </Group>
      <div className="flex flex-col gap-2">
        <Pill icon={KeyRound} label="Reset password" />
        <Pill icon={Trash2} label="Delete user" danger />
      </div>
    </>
  );
}

// ---------- A new user ----------

export function NewUser() {
  return (
    <>
      <TitleLine title="New user" />
      <Band className="gap-4 px-4 py-4">
        <Field label="Username" note="Usernames are stored in lowercase." />
        <Field label="Email" />
      </Band>
      <p className="text-center text-small text-fg-muted">
        They choose their own password the first time they sign in.
      </p>
      <div className="flex justify-center">
        <Button>Create</Button>
      </div>
    </>
  );
}

function Field({ label, note }: { label: string; note?: string }) {
  return (
    <label className="flex flex-col gap-1.5">
      <span className="text-small font-medium">{label}</span>
      <input className="field min-h-11 rounded-field px-3 outline-none focus-visible:focus-ring" />
      <FieldNote note={note} />
    </label>
  );
}

function FieldNote({ note }: { note: string | undefined }) {
  if (!note) return null;
  return <span className="text-small text-fg-muted">{note}</span>;
}

// ---------- Storage ----------

export function Storage({ w }: Props) {
  const owners = ownersOf(w);
  return (
    <>
      <TitleLine title="Storage" about={about.storage} count={storageTitleCount(w)} />
      {folders(w).length === 0 && <NothingYet />}
      {owners.map((p) => (
        <Group key={p.name} heading={p.name} end={count(p.count)}>
          <div className="px-4 pt-3 pb-1">
            <ShareBar parts={folderParts(p.folders)} whole={p.count} />
          </div>
          {p.folders.map((f) => (
            <FolderRow key={f.path} f={f} />
          ))}
        </Group>
      ))}
      <CreateButton text="Add folder" />
    </>
  );
}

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

export function Work({ w }: Props) {
  return (
    <>
      <TitleLine title="Work items" about={about.work} />
      <div className="-my-5 flex justify-end">
        <Button variant="secondary" className="-me-4">
          Queue work
        </Button>
      </div>
      <Section heading="Workers" empty={w.workers.length === 0}>
        {w.workers.map((wk) => (
          <div key={wk.name} className="flex items-center justify-between gap-3 px-4 py-3">
            <span className="font-semibold">{wk.name}</span>
            <Status tone={wk.tone}>{wk.state}</Status>
          </div>
        ))}
      </Section>
      <Items heading="Active" items={w.active} />
      <Section heading="Schedules" empty={false}>
        {w.schedules.map((s) => (
          <ScheduleRow key={s.kind} s={s} />
        ))}
      </Section>
      <Items heading="Finished" items={w.finished} />
    </>
  );
}

function Section({
  heading,
  empty,
  children,
}: {
  heading: string;
  empty: boolean;
  children: ReactNode;
}) {
  return (
    <Group heading={heading}>
      {empty && <p className="px-4 py-3 text-center text-fg-muted">Nothing here yet.</p>}
      {children}
    </Group>
  );
}

function Items({ heading, items }: { heading: string; items: Item[] }) {
  return (
    <Section heading={heading} empty={items.length === 0}>
      {items.map((item) => (
        <ItemRow key={item.id} item={item} />
      ))}
    </Section>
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
      <span data-tone={item.tone} className="status text-small">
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

function ScheduleRow({ s }: { s: Schedule }) {
  return (
    <div className="flex flex-col px-4 py-3">
      <span className="flex items-baseline justify-between gap-3">
        <span className="font-semibold">{s.kind}</span>
        <span className="text-small text-fg-muted">{s.every}</span>
      </span>
      <ScheduleLast s={s} />
    </div>
  );
}

function ScheduleLast({ s }: { s: Schedule }) {
  if (s.warn) return <Status tone="bad">{s.last}</Status>;
  return <span className="text-small text-fg-muted">{s.last}</span>;
}
