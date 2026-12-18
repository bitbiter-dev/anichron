import { Pencil, TriangleAlert } from 'lucide-react';
import { useState } from 'react';
import { Button } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import { Band } from '../../../shared/ui/Band';
import { Folded } from '../../../shared/ui/Folded';
import { linkStyles } from '../../../shared/ui/Row';
import { InlineFailure, ItemLink, titleButton } from './parts';
import { ScheduleEditor } from './ScheduleEditor';
import { useScheduleEditor } from './use-schedule-editor';
import type { Sections } from './use-sections';
import { type ScheduleRow, type ScheduleStatus, useSchedules } from './use-schedules';

type Open = (id: string) => void;
type Edit = (row: ScheduleRow) => void;

export function Schedules({ sections }: { sections: Sections }) {
  const { t } = useTranslation();
  const screen = useSchedules(sections.show);
  const editor = useScheduleEditor();
  return (
    <Band title={t('workItems.schedules.title')} about={t('workItems.schedules.about')}>
      <Folded
        label={t('workItems.schedules.title')}
        size={screen.rows.length}
        empty={screen.empty}
        items={screen.rows}
        keyOf={(row) => row.kind}
        render={(row) => <Row row={row} open={screen.open} edit={editor.start} />}
        {...sections.foldOf('Schedules')}
      />
      <InlineFailure failure={screen.failure} />
      {editor.editing && <ScheduleEditor editor={editor} editing={editor.editing} />}
    </Band>
  );
}

function Row({ row, open, edit }: { row: ScheduleRow; open: Open; edit: Edit }) {
  const [expanded, setExpanded] = useState(false);
  return (
    <div className="flex flex-col gap-1 px-4 py-3">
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
    </div>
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
            className={(state) => titleButton(state)}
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
          className={(state) =>
            linkStyles({
              ...state,
              class: '-my-2 flex size-11 items-center justify-center rounded-full',
            })
          }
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

function Status({ status, open }: { status: ScheduleStatus; open: Open }) {
  if (status.warn) return <Warning text={status.text} />;
  if (status.itemId === undefined) return <span className="text-small">{status.text}</span>;
  return <ItemLink id={status.itemId} text={status.text} open={open} small />;
}

function Warning({ text }: { text: string }) {
  return (
    <span className="flex items-center gap-1.5 text-small text-danger">
      <TriangleAlert aria-hidden className="size-4 shrink-0" />
      {text}
    </span>
  );
}
