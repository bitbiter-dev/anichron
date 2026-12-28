import { useTranslation } from 'react-i18next';
import {
  Button,
  Text,
  UNSTABLE_Toast as Toast,
  UNSTABLE_ToastContent as ToastContent,
  UNSTABLE_ToastRegion as ToastRegion,
} from 'react-aria-components';
import type { QueuedToast, ToastAction, Toasts as ToastQueue } from '../toasts';
import { useLeavingToast } from '../use-leaving-toast';
import { usePinned } from './pinned';
import { focusVariant, pressVariant, tv } from './tv';

export const toastStyles = tv({
  base: 'flex min-h-11 toast-width items-center gap-4 rounded-field py-1 pr-1 pl-4 text-small text-fg glass-float',
  variants: {
    ...focusVariant,
  },
});

export const toastMessageStyles = 'min-w-0 flex-1 py-2 only:pr-3 only:text-center';

const toastActionStyles = tv({
  base: 'min-h-11 shrink-0 press rounded-full px-4 font-semibold text-fg underline',
  variants: { ...focusVariant, ...pressVariant },
});

const shellStyles =
  'toast-width pt-2 outline-none data-leaving:pointer-events-none data-leaving:overflow-hidden';

const regionStyles = tv({
  base: 'fixed inset-x-0 above-bottom-bar toast-region z-30 flex flex-col items-center px-4 outline-none',
  variants: { inPlayer: { true: 'scheme-dark' } },
});

interface ToastsProps {
  toasts: ToastQueue;
  inPlayer?: boolean;
}

export function Toasts({ toasts, inPlayer }: ToastsProps) {
  return (
    <ToastRegion queue={toasts.queue} className={regionStyles({ inPlayer })}>
      {({ toast }) => <LeavingToast toasts={toasts} toast={toast} />}
    </ToastRegion>
  );
}

function LeavingToast({ toasts, toast }: { toasts: ToastQueue; toast: QueuedToast }) {
  const { t } = useTranslation();
  const { shell, card, press } = useLeavingToast(toasts, toast);
  const pin = usePinned('toast');
  return (
    <Toast toast={toast} {...shell} className={shellStyles}>
      {(states) => (
        <div ref={card} className={toastStyles({ ...pin(states), className: 'animate-toast-in' })}>
          <ToastContent role="status" className={toastMessageStyles}>
            <Text slot="title">{t(toast.content.message, { ...toast.content.values })}</Text>
          </ToastContent>
          <Action action={toast.content.action} press={press} />
        </div>
      )}
    </Toast>
  );
}

interface ActionProps {
  action: ToastAction | undefined;
  press: (action: ToastAction) => void;
}

function Action({ action, press }: ActionProps) {
  const { t } = useTranslation();
  if (!action) return null;
  return (
    <Button
      onPress={() => {
        press(action);
      }}
      className={(state) => toastActionStyles(state)}
    >
      {t(action.label)}
    </Button>
  );
}
