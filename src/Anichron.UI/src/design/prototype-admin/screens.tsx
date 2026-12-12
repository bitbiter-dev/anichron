// PROTOTYPE, throwaway: every Admin screen in C. See prototype.ts.
import {
  ChevronRight,
  FolderPlus,
  ChevronDown,
  KeyRound,
  type LucideIcon,
  Trash2,
  UserPlus,
} from 'lucide-react';
import { type ReactNode, useState } from 'react';
import { Button } from '../../shared/ui/Button';
import { Switch } from '../../shared/ui/Switch';
import { TickMark } from '../../shared/ui/TickMark';
import { Band, Dot, Group, Pill, RowLink, ShareBar, Status, TitleLine } from './parts';
import {
  about,
  count,
  type Folder,
  folderMark,
  folderTone,
  go,
  type Headline,
  hiddenPeople,
  type Item,
  libraryLine,
  peopleShown,
  type Person,
  personParts,
  plural,
  type Schedule,
  type Screen,
  selectedUser,
  shortPath,
  statusLine,
  type StorageRow,
  selectionActions,
  storageRows,
  toggled,
  allOrNone,
  type Worker,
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
      <StorageBand w={w} />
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
      <StorageBand w={w} />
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

function RowAction({ icon: Icon, label, to }: { icon: LucideIcon; label: string; to?: Screen }) {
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
    <Group heading="Workers" end={plural(workers.length, 'Worker', 'Workers')}>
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
    <div className="flex min-h-12 items-center justify-between gap-3 px-4 py-3">
      <span className="flex min-w-0 flex-col">
        <span className="truncate font-semibold">{wk.name}</span>
        <span className="truncate text-small text-fg-muted">{wk.detail}</span>
      </span>
      <Status tone={wk.tone}>{wk.state}</Status>
    </div>
  );
}

export function WorkersPage({ w }: Props) {
  return (
    <>
      <TitleLine title="Workers" about={about.workers} count={count(w.workers.length)} />
      <div className="-my-5 flex justify-end">
        <Button variant="secondary" className="-me-4">
          Queue work
        </Button>
      </div>
      <Section empty={w.workers.length === 0}>
        {w.workers.map((wk) => (
          <WorkerRow key={wk.name} wk={wk} />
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

// ---------- Storage, a band on the hub ----------

function StorageBand({ w }: { w: World }) {
  const rows = storageRows(w);
  const [open, setOpen] = useState(false);
  const [editing, setEditing] = useState(false);
  const [selected, setSelected] = useState<ReadonlySet<string>>(new Set());
  const stop = () => {
    setEditing(false);
    setSelected(new Set());
  };
  return (
    <section className="flex flex-col gap-2">
      <div className="flex min-h-6 items-center justify-between gap-3 px-4 text-small font-semibold text-fg-muted">
        <h2>Storage</h2>
        <StorageControls
          rows={rows}
          editing={editing}
          edit={() => {
            setEditing(true);
          }}
          stop={stop}
          selectAll={() => {
            setSelected(allOrNone(rows, selected));
          }}
          allSelected={selected.size === rows.length}
        />
      </div>
      <Band>
        {(open || editing ? rows : []).map((row) => (
          <StorageLine
            key={row.key}
            row={row}
            editing={editing}
            selected={selected.has(row.key)}
            toggle={() => {
              setSelected(toggled(selected, row.key));
            }}
          />
        ))}
        <StorageFoot
          editing={editing}
          rows={rows.length}
          open={open}
          toggle={() => {
            setOpen(!open);
          }}
        />
      </Band>
      <SelectionBar editing={editing} actions={selectionActions(rows, selected)} />
    </section>
  );
}

interface ControlsProps {
  rows: StorageRow[];
  editing: boolean;
  edit: () => void;
  stop: () => void;
  selectAll: () => void;
  allSelected: boolean;
}

function StorageControls({ rows, editing, edit, stop, selectAll, allSelected }: ControlsProps) {
  if (editing)
    return (
      <span className="flex items-center gap-4">
        <TextAction onPress={selectAll}>{allSelected ? 'Deselect all' : 'Select all'}</TextAction>
        <TextAction onPress={stop}>Cancel</TextAction>
      </span>
    );
  return (
    <span className="flex items-center gap-4">
      <span className="font-normal tabular-nums">{plural(rows.length, 'folder', 'folders')}</span>
      <EditAction shown={rows.length > 0} edit={edit} />
    </span>
  );
}

function EditAction({ shown, edit }: { shown: boolean; edit: () => void }) {
  if (!shown) return null;
  return <TextAction onPress={edit}>Edit</TextAction>;
}

function TextAction({ onPress, children }: { onPress: () => void; children: string }) {
  return (
    <button
      type="button"
      onClick={onPress}
      className="-my-3 min-h-11 rounded-full px-1 text-body font-semibold text-accent outline-none focus-visible:focus-ring"
    >
      {children}
    </button>
  );
}

interface LineProps {
  row: StorageRow;
  editing: boolean;
  selected: boolean;
  toggle: () => void;
}

function StorageLine({ row, editing, selected, toggle }: LineProps) {
  const content = (
    <>
      <EditTick editing={editing} selected={selected} />
      <span className="flex min-w-0 flex-1 flex-col">
        <span className="flex items-baseline justify-between gap-3">
          <span className="font-semibold">{row.owner}</span>
          <FolderCount f={row.folder} />
        </span>
        <span className="truncate text-small text-fg-muted">{row.folder.path}</span>
      </span>
    </>
  );
  const Line = editing ? SelectableLine : StaticLine;
  return (
    <Line selected={selected} toggle={toggle}>
      {content}
    </Line>
  );
}

const lineStyles =
  'flex min-h-12 w-full items-center gap-3 px-4 py-2.5 text-left outline-none focus-visible:focus-ring-inset';

function SelectableLine({
  selected,
  toggle,
  children,
}: {
  selected: boolean;
  toggle: () => void;
  children: ReactNode;
}) {
  return (
    <button type="button" aria-pressed={selected} onClick={toggle} className={lineStyles}>
      {children}
    </button>
  );
}

function StaticLine({ children }: { selected: boolean; toggle: () => void; children: ReactNode }) {
  return <div className={lineStyles}>{children}</div>;
}

function EditTick({ editing, selected }: { editing: boolean; selected: boolean }) {
  if (!editing) return null;
  return <TickMark selected={selected} />;
}

interface FootProps {
  editing: boolean;
  rows: number;
  open: boolean;
  toggle: () => void;
}

function StorageFoot({ editing, rows, open, toggle }: FootProps) {
  if (editing) return null;
  return (
    <div className="flex min-h-12 items-center justify-between">
      <Fold hidden={rows} open={open} toggle={toggle} />
      <RowAction icon={FolderPlus} label="Add folder" />
    </div>
  );
}

function SelectionBar({
  editing,
  actions,
}: {
  editing: boolean;
  actions: ReturnType<typeof selectionActions>;
}) {
  if (!editing || actions.n === 0) return null;
  return (
    <div className="absolute inset-x-4 bottom-28 z-20 flex justify-center gap-2">
      <Button>{`${actions.toggle} ${String(actions.n)}`}</Button>
      <button
        type="button"
        data-danger
        className="pill-action min-h-11 rounded-full px-6 font-semibold shadow-lg outline-none focus-visible:focus-ring"
      >
        {`Remove ${String(actions.n)}`}
      </button>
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
      <NoFolders shown={p.folders.length === 0} />
    </Group>
  );
}

function NoFolders({ shown }: { shown: boolean }) {
  if (!shown) return null;
  return <p className="px-4 py-3 text-fg-muted">No storage folder yet.</p>;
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

// ---------- Work items ----------

function Section({
  heading,
  empty,
  children,
}: {
  heading?: string;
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
