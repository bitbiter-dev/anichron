import { Outlet, useRouter } from '@tanstack/react-router';
import type { ParseKeys } from 'i18next';
import { Toasts } from '../shared/ui/Toast';
import { BottomBar } from './BottomBar';
import { useScreen } from './screen';
import { StatusStrip } from './StatusStrip';
import { TopBar } from './TopBar';
import { UpdateNotice } from './UpdateNotice';

export function Shell() {
  const screen = useScreen();
  const { toasts } = useRouter().options.context;
  return (
    <div className="mx-auto min-h-dvh max-w-(--shell-width) pb-24 [--shell-width:var(--container-5xl)] bottom-bar-host">
      {screen && <ScreenTop title={screen.title} />}
      <Outlet />
      <UpdateNotice />
      <Toasts toasts={toasts} />
      <BottomBar />
    </div>
  );
}

function ScreenTop({ title }: { title: ParseKeys | undefined }) {
  return title ? <TopBar title={title} /> : <StatusStrip />;
}
