import { UserRound } from 'lucide-react';
import { Button, Dialog, DialogTrigger, Heading, Modal, ModalOverlay } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import { CloseButton } from '../shared/ui/CloseButton';
import { scrimMotion, sheetMotion } from '../shared/ui/motion-classes';
import { useSignOut } from '../shared/use-sign-out';
import { barIcon } from '../shared/ui/Pill';
import { pillActionStyles } from '../shared/ui/PillAction';
import { slotButton } from '../shared/ui/ReturnButton';
import { RouteLink } from '../shared/ui/RouteLink';

export function AccountButton({ show }: { show: () => void }) {
  const { t } = useTranslation();
  return (
    <DialogTrigger>
      <Button
        aria-label={t('settings.account')}
        onFocus={show}
        className={(state) => slotButton(state)}
      >
        <UserRound aria-hidden className={barIcon} />
      </Button>
      <AccountDialog />
    </DialogTrigger>
  );
}

function AccountDialog() {
  const { t } = useTranslation();
  const signOut = useSignOut();
  return (
    <ModalOverlay
      isDismissable
      className={`fixed inset-0 z-40 flex items-end justify-center bg-scrim/25 px-4 pb-(--bottom-bar-bottom) backdrop-blur-sm ${scrimMotion}`}
    >
      <Modal
        className={`w-full max-w-sm origin-bottom rounded-card bg-bubble p-5 text-fg shadow-(--shadow-glass) ${sheetMotion}`}
      >
        <Dialog className="flex flex-col gap-5 outline-none">
          {({ close }) => (
            <>
              <div className="flex items-center justify-between gap-3">
                <Heading slot="title" className="text-title font-bold">
                  {t('settings.account')}
                </Heading>
                <CloseButton close={close} />
              </div>
              <div className="flex flex-col gap-2">
                <RouteLink
                  to="/settings/password"
                  look={(state) => pillActionStyles({ ...state, on: 'bubble' })}
                >
                  {t('settings.changePassword')}
                </RouteLink>
                <Button
                  onPress={signOut}
                  className={(state) =>
                    pillActionStyles({ ...state, tone: 'danger', on: 'bubble' })
                  }
                >
                  {t('signOut')}
                </Button>
              </div>
            </>
          )}
        </Dialog>
      </Modal>
    </ModalOverlay>
  );
}
