import { createLink, useRouter } from '@tanstack/react-router';
import { UserRound } from 'lucide-react';
import {
  Button,
  Dialog,
  DialogTrigger,
  Heading,
  Link,
  type LinkProps,
  Modal,
  ModalOverlay,
} from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import { CloseButton } from '../shared/ui/CloseButton';
import { barIcon, returnButton } from './bar-buttons';

export function AccountButton({ show }: { show: () => void }) {
  const { t } = useTranslation();
  return (
    <DialogTrigger>
      <Button aria-label={t('settings.account')} onFocus={show} className={returnButton()}>
        <UserRound aria-hidden className={barIcon()} />
      </Button>
      <AccountDialog />
    </DialogTrigger>
  );
}

const pillStyles =
  'flex min-h-13 w-full items-center rounded-full px-5 font-semibold outline-none focus-visible:focus-ring press';

function AccountDialog() {
  const { t } = useTranslation();
  const { api } = useRouter().options.context;
  return (
    <ModalOverlay
      isDismissable
      className="fixed inset-0 z-40 flex items-end justify-center bg-scrim/25 px-4 pb-(--bottom-bar-bottom) backdrop-blur-sm"
    >
      <Modal className="w-full max-w-sm rounded-card bg-bubble p-5 text-fg shadow-(--shadow-glass)">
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
                <PillLink to="/settings/password" className={`${pillStyles} bg-fg/7`}>
                  {t('settings.changePassword')}
                </PillLink>
                <Button
                  onPress={() => void api.session.logout()}
                  className={`${pillStyles} bg-danger/6 text-danger`}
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

function Pill(props: LinkProps) {
  return <Link {...props} data-status={undefined} />;
}

const PillLink = createLink(Pill);
