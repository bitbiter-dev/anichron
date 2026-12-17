import { useTranslation } from 'react-i18next';
import {
  Button,
  type QueuedToast,
  Text,
  UNSTABLE_Toast as Toast,
  UNSTABLE_ToastContent as ToastContent,
  UNSTABLE_ToastRegion as ToastRegion,
} from 'react-aria-components';
import type { ToastAction, ToastMessage, Toasts as ToastQueue } from '../toasts';
import { usePinned } from './pinned';
import { focusVariant, pressVariant, tv } from './tv';

export const toastStyles = tv({
  base: 'flex min-h-11 toast-width items-center gap-4 rounded-field py-1 pr-1 pl-4 text-small text-fg glass-card',
  variants: {
    ...focusVariant,
  },
});

const toastMessageStyles = 'min-w-0 flex-1 py-2';

const toastActionStyles = tv({
  base: 'min-h-11 shrink-0 press rounded-full px-4 font-semibold text-fg underline',
  variants: { ...focusVariant, ...pressVariant },
});

const regionStyles = tv({
  base: 'fixed inset-x-0 above-bottom-bar toast-region z-30 flex flex-col items-center gap-2 px-4 outline-none',
  variants: { inPlayer: { true: 'scheme-dark' } },
});

interface ToastsProps {
  toasts: ToastQueue;
  inPlayer?: boolean;
}

export function Toasts({ toasts, inPlayer }: ToastsProps) {
  const { t } = useTranslation();
  return (
    <ToastRegion queue={toasts.queue} className={regionStyles({ inPlayer })}>
      {({ toast }) => (
        <OneToast
          message={t(toast.content.message, { ...toast.content.values })}
          action={toast.content.action}
          toast={toast}
          close={() => {
            toasts.close(toast.key);
          }}
        />
      )}
    </ToastRegion>
  );
}

interface OneToastProps extends ActionProps {
  message: string;
  toast: QueuedToast<ToastMessage>;
}

function OneToast({ message, toast, ...action }: OneToastProps) {
  const pin = usePinned('toast');
  return (
    <Toast toast={toast} className={(state) => toastStyles(pin(state))}>
      <ToastContent role="status" className={toastMessageStyles}>
        <Text slot="title">{message}</Text>
      </ToastContent>
      <Action {...action} />
    </Toast>
  );
}

interface ActionProps {
  action: ToastAction | undefined;
  close: () => void;
}

function Action({ action, close }: ActionProps) {
  const { t } = useTranslation();
  if (!action) return null;
  return (
    <Button
      onPress={() => {
        close();
        action.onAction();
      }}
      className={(state) => toastActionStyles(state)}
    >
      {t(action.label)}
    </Button>
  );
}
