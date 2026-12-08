import { Pencil, TriangleAlert } from 'lucide-react';
import { useId, useState } from 'react';
import { Button } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import { Card } from '../../shared/ui/Card';
import { Stack } from '../../shared/ui/Stack';
import { ScheduleEditor } from './ScheduleEditor';
import { useScheduleEditor } from './use-schedule-editor';
import type { Sections } from './use-sections';
import {
  type ScheduleRow,
  type ScheduleStatus,
  type SchedulesScreen,
  useSchedules,
} from './use-schedules';

type Open = (id: string) => void;
type Edit = (row: ScheduleRow) => void;

export function Schedules({ sections }: { sections: Sections }) {
  const { t } = useTranslation();
  const screen = useSchedules(sections.show);
  const editor = useScheduleEditor();
  const headingId = useId();
  return (
    <section aria-labelledby={headingId} className="flex flex-col gap-3">
      <Stack
        heading={
          <h2 id={headingId} className="font-semibold">
            {t('workItems.schedules.title')}
          </h2>
        }
        size={screen.rows.length}
        hasTop={screen.top !== undefined}
        top={screen.top && <Preview row={screen.top} />}
        showAll={t('workItems.schedules.showAll', { count: screen.rows.length })}
        expanded={sections.expanded('Schedules')}
        onExpand={() => {
          sections.expand('Schedules');
        }}
        onCollapse={() => {
          sections.collapse('Schedules');
        }}
      >
        <ScheduleList screen={screen} edit={editor.start} />
      </Stack>
      {screen.failure && <p className="text-small text-fg-muted">{t(screen.failure)}</p>}
      {editor.editing && <ScheduleEditor editor={editor} editing={editor.editing} />}
    </section>
  );
}

function ScheduleList({ screen, edit }: { screen: SchedulesScreen; edit: Edit }) {
  const { t } = useTranslation();
  return (
    <ul aria-label={t('workItems.schedules.title')} className="flex flex-col gap-3 empty:hidden">
      {screen.rows.map((row) => (
        <Row key={row.kind} row={row} open={screen.open} edit={edit} />
      ))}
    </ul>
  );
}

function Row({ row, open, edit }: { row: ScheduleRow; open: Open; edit: Edit }) {
  const [expanded, setExpanded] = useState(false);
  return (
    <Card as="li" className="gap-1">
      <Header
        row={row}
        expanded={expanded}
        toggle={() => {
          setExpanded(!expanded);
        }}
        edit={() => {
          edit(row);
        }}
      />
      <Status status={row.summary} open={open} />
      {expanded && <Lines row={row} open={open} />}
    </Card>
  );
}

interface HeaderProps {
  row: ScheduleRow;
  expanded: boolean;
  toggle: () => void;
  edit: () => void;
}

function Header({ row, expanded, toggle, edit }: HeaderProps) {
  const { t } = useTranslation();
  return (
    <div className="flex items-center justify-between gap-3">
      <h3 className="font-semibold">
        {row.expandable ? (
          <Button
            aria-expanded={expanded}
            onPress={toggle}
            className="rounded text-left outline-none focus-visible:focus-ring"
          >
            {row.title}
          </Button>
        ) : (
          row.title
        )}
      </h3>
      <div className="flex items-center gap-1">
        <span className="text-small text-fg-muted">{row.every}</span>
        <Button
          aria-label={t('workItems.schedules.edit.open', { kind: row.title })}
          onPress={edit}
          className="-my-2 flex size-11 items-center justify-center rounded-full text-accent outline-none focus-visible:focus-ring"
        >
          <Pencil aria-hidden className="size-4" />
        </Button>
      </div>
    </div>
  );
}

function Lines({ row, open }: { row: ScheduleRow; open: Open }) {
  return (
    <dl
      aria-label={row.title}
      className="mt-2 grid grid-cols-[auto_1fr] gap-x-3 gap-y-1 text-small"
    >
      {row.lines.map((line) => (
        <div key={line.key} className="contents">
          <dt className="break-all text-fg-muted">{line.who}</dt>
          <dd>
            <Status status={line} open={open} />
          </dd>
        </div>
      ))}
    </dl>
  );
}

function Status({ status, open }: { status: ScheduleStatus; open?: Open }) {
  if (status.warn) return <Warning text={status.text} />;
  if (status.itemId === undefined || !open)
    return <span className="text-small">{status.text}</span>;
  return <ItemLink id={status.itemId} text={status.text} open={open} />;
}

function Warning({ text }: { text: string }) {
  return (
    <span className="flex items-center gap-1.5 text-small text-danger">
      <TriangleAlert aria-hidden className="size-4 shrink-0" />
      {text}
    </span>
  );
}

function ItemLink({ id, text, open }: { id: string; text: string; open: Open }) {
  return (
    <Button
      onPress={() => {
        open(id);
      }}
      className="rounded text-left text-small text-accent underline outline-none focus-visible:focus-ring"
    >
      {text}
    </Button>
  );
}

function Preview({ row }: { row: ScheduleRow }) {
  return (
    <Card className="gap-1">
      <div className="flex items-center justify-between gap-3">
        <span className="font-semibold">{row.title}</span>
        <span className="text-small text-fg-muted">{row.every}</span>
      </div>
      <Status status={row.summary} />
    </Card>
  );
}
