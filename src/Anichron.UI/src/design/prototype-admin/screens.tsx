// PROTOTYPE, throwaway: every Admin screen in C. See prototype.ts.
import {
  ChevronRight,
  Power,
  PowerOff,
  ChevronDown,
  KeyRound,
  type LucideIcon,
  Plus,
  Trash2,
  UserPlus,
} from 'lucide-react';
import { type ReactNode, useState } from 'react';
import { Button } from '../../shared/ui/Button';
import { Switch } from '../../shared/ui/Switch';
import { Band, Dot, Group, NothingYet, Pill, RowLink, ShareBar, Status, TitleLine } from './parts';
import {
  about,
  count,
  type Folder,
  folderMark,
  folders,
  folderTone,
  go,
  type Headline,
  hiddenPeople,
  type Item,
  libraryLine,
  ownersOf,
  peopleShown,
  type Person,
  personParts,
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
  ownerMark,
  workerStates,
  type World,
} from './prototype';

interface Props {
  w: World;
  headline: Headline;
}

// ---------- Admin: the library's people and the Workers live here, nowhere else ----------

export function Hub(props: Props) {
  const Top = hubTops[props.headline];
  return (
    <>
      <h1 className="sr-only">Admin</h1>
      <Top {...props} />
      <Sections w={props.w} />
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
      <Workers workers={w.workers} />
      <People w={w} end={plural(w.people.length, 'person', 'people')} />
    </>
  );
}

function StatusTop({ w }: Props) {
  return (
    <>
      <Greeting>{statusLine(w)}</Greeting>
      <Concerns w={w} />
      <Workers workers={w.workers} />
      <People w={w} end={libraryLine(w.total)} />
    </>
  );
}

const hubTops = { library: LibraryTop, status: StatusTop };

function People({ w, end }: { w: World; end: string }) {
  const [open, setOpen] = useState(false);
  return (
    <Group heading="People" end={end}>
      {peopleShown(w.people, open).map((p) => (
        <PersonRow key={p.name} p={p} total={w.total} />
      ))}
      <div className="flex min-h-12 items-center justify-between">
        <Fold
          hidden={hiddenPeople(w.people)}
          open={open}
          toggle={() => {
            setOpen(!open);
          }}
        />
        <RowAction icon={UserPlus} label="Add a person" to="new user" />
      </div>
    </Group>
  );
}

function PersonRow({ p, total }: { p: Person; total: number }) {
  return (
    <RowLink
      to="user"
      title={
        <span className="flex items-baseline justify-between gap-3">
          <NameLine p={p} />
          <span className="text-small font-normal text-fg-muted tabular-nums">
            {count(p.count)}
          </span>
        </span>
      }
      detail={
        <span className="block pt-1.5">
          <ShareBar parts={personParts(p)} whole={total} />
        </span>
      }
    />
  );
}

function NameLine({ p }: { p: Person }) {
  return (
    <span className="flex min-w-0 items-baseline gap-2">
      {p.name}
      <span className="truncate text-small font-normal text-fg-muted">{p.marks.join(', ')}</span>
    </span>
  );
}

function Fold({ hidden, open, toggle }: { hidden: number; open: boolean; toggle: () => void }) {
  if (hidden === 0) return <span />;
  return (
    <button
      type="button"
      aria-expanded={open}
      onClick={toggle}
      className="flex min-h-12 items-center gap-2 rounded-full px-4 text-left text-fg-muted outline-none focus-visible:focus-ring"
    >
      <ChevronDown aria-hidden className="fold-chevron size-5" />
      {open ? 'Show fewer' : 'Show all'}
    </button>
  );
}

function RowAction({ icon: Icon, label, to }: { icon: LucideIcon; label: string; to: Screen }) {
  return (
    <a
      href="#action"
      onClick={go(to)}
      className="flex min-h-12 items-center gap-2 rounded-full px-4 font-semibold text-accent outline-none focus-visible:focus-ring"
    >
      <Icon aria-hidden className="size-5" />
      {label}
    </a>
  );
}

function Concerns({ w }: { w: World }) {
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

function Workers({ workers }: { workers: Worker[] }) {
  return (
    <Group heading="Workers">
      <a
        href="#workers"
        onClick={go('workers')}
        className="flex min-h-12 items-center justify-between gap-3 px-4 py-3 outline-none focus-visible:focus-ring-inset"
      >
        <WorkerStates workers={workers} />
        <ChevronRight aria-hidden className="size-5 text-fg-muted" />
      </a>
    </Group>
  );
}

function WorkerStates({ workers }: { workers: Worker[] }) {
  if (workers.length === 0)
    return <span className="text-fg-muted">No Worker has reported yet</span>;
  return (
    <span className="flex flex-wrap items-center gap-x-4 gap-y-1">
      {workerStates(workers).map(({ tone, text }) => (
        <Status key={text} tone={tone}>
          <span className="text-body tabular-nums">{text}</span>
        </Status>
      ))}
    </span>
  );
}

function WorkerRow({ wk }: { wk: Worker }) {
  return (
    <a
      href="#worker"
      onClick={go(wk.tone === 'good' ? 'work' : undefined)}
      className="flex min-h-12 items-center justify-between gap-3 px-4 py-3 outline-none focus-visible:focus-ring-inset"
    >
      <span className="flex min-w-0 flex-col">
        <span className="truncate font-semibold">{wk.name}</span>
        <span className="truncate text-small text-fg-muted">{wk.detail}</span>
      </span>
      <Status tone={wk.tone}>{wk.state}</Status>
    </a>
  );
}

export function WorkersPage({ w }: Props) {
  return (
    <>
      <TitleLine title="Workers" about={about.workers} count={count(w.workers.length)} />
      {w.workers.length === 0 && <NothingYet />}
      <WorkerBand workers={w.workers} />
    </>
  );
}

function WorkerBand({ workers }: { workers: Worker[] }) {
  if (workers.length === 0) return null;
  return (
    <Group>
      {workers.map((wk) => (
        <WorkerRow key={wk.name} wk={wk} />
      ))}
    </Group>
  );
}

function Sections({ w }: { w: World }) {
  const s = sectionSummaries(w);
  return (
    <Group>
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

function CreateButton({ text }: { text: string }) {
  return (
    <div className="flex justify-center">
      <Button>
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
      <FolderShares folders={p.folders} />
      <RowLink
        to="storage"
        title="Storage folders"
        end={plural(p.folders.length, 'folder', 'folders')}
      />
    </Group>
  );
}

function FolderShares({ folders: list }: { folders: Folder[] }) {
  if (list.length === 0) return null;
  return (
    <div className="flex flex-col gap-2 px-4 pt-3 pb-1">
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
      <Owners owners={owners} />
      <CreateButton text="Add folder" />
    </>
  );
}

function Owners({ owners }: { owners: Person[] }) {
  if (owners.length === 0) return null;
  return (
    <Group>
      {owners.map((p) => (
        <Owner key={p.name} p={p} />
      ))}
    </Group>
  );
}

function Owner({ p }: { p: Person }) {
  const [open, setOpen] = useState(false);
  const mark = ownerMark(p);
  return (
    <>
      <button
        type="button"
        aria-expanded={open}
        onClick={() => {
          setOpen(!open);
        }}
        className="flex min-h-12 items-center justify-between gap-3 px-4 py-3 text-left outline-none focus-visible:focus-ring-inset"
      >
        <span className="font-semibold">{p.name}</span>
        <span className="flex items-center gap-1 text-small text-fg-muted">
          <span data-tone={mark.tone} className="status tabular-nums">
            {mark.text}
          </span>
          <ChevronDown aria-hidden className="fold-chevron size-5" />
        </span>
      </button>
      <OwnerFolders open={open} folders={p.folders} />
    </>
  );
}

function OwnerFolders({ open, folders: list }: { open: boolean; folders: Folder[] }) {
  if (!open) return null;
  return list.map((f) => <FolderRow key={f.path} f={f} />);
}

function FolderRow({ f }: { f: Folder }) {
  const Toggle = f.disabled ? Power : PowerOff;
  return (
    <div
      data-disabled={f.disabled || undefined}
      className="folder flex min-h-11 items-center gap-2 ps-8 pe-2"
    >
      <span className="min-w-0 flex-1 truncate">{shortPath(f.path)}</span>
      <FolderCount f={f} />
      <IconAction
        icon={Toggle}
        label={`${f.disabled ? 'Enable' : 'Disable'} ${shortPath(f.path)}`}
      />
      <IconAction icon={Trash2} label={`Remove ${shortPath(f.path)}`} danger />
    </div>
  );
}

function IconAction({
  icon: Icon,
  label,
  danger,
}: {
  icon: LucideIcon;
  label: string;
  danger?: boolean;
}) {
  return (
    <button
      type="button"
      aria-label={label}
      title={label}
      data-danger={danger || undefined}
      className="icon-action -my-1 flex size-10 shrink-0 press items-center justify-center rounded-full outline-none focus-visible:focus-ring"
    >
      <Icon aria-hidden className="size-4.5" />
    </button>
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
