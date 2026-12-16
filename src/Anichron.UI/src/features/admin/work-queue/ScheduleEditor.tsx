import { useTranslation } from 'react-i18next';
import { Modal } from '../../../shared/ui/Modal';
import { NumberField } from '../../../shared/ui/NumberField';
import type { Editing, ScheduleEditorScreen } from './use-schedule-editor';

interface ScheduleEditorProps {
  editor: ScheduleEditorScreen;
  editing: Editing;
}

export function ScheduleEditor({ editor, editing }: ScheduleEditorProps) {
  const { t } = useTranslation();
  return (
    <Modal
      isOpen={editing.isOpen}
      title={editing.title}
      onClose={editor.close}
      buttons={{
        dismiss: t('cancel'),
        action: {
          label: t('workItems.schedules.edit.save'),
          onPress: editing.save.run,
          isDisabled: editing.save.isDisabled,
        },
      }}
    >
      <div className="flex justify-center gap-8">
        <NumberField
          label={t('workItems.schedules.edit.days')}
          value={editor.days.value}
          minValue={0}
          maxValue={editor.days.max}
          onChange={editor.days.change}
        />
        <NumberField
          label={t('workItems.schedules.edit.hours')}
          value={editor.hours.value}
          minValue={0}
          maxValue={editor.hours.max}
          onChange={editor.hours.change}
        />
      </div>
      <p role="status" className="text-center text-small">
        {editing.note}
      </p>
      {editor.failure && (
        <p key={editor.failure} role="alert" className="animate-rise text-small text-danger">
          {t(editor.failure, editor.bounds)}
        </p>
      )}
    </Modal>
  );
}
