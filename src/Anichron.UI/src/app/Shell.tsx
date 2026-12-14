import { Outlet, useRouter } from '@tanstack/react-router';
import { useState } from 'react';
import { createTopBar, TopBarContext } from '../shared/top-bar';
import { Toasts } from '../shared/ui/Toast';
import { BottomBar } from './BottomBar';
import { useScreen } from './screen';
import { TopBar } from './TopBar';
import { UpdateNotice } from './UpdateNotice';

export function Shell() {
  const screen = useScreen();
  const { toasts } = useRouter().options.context;
  const [bar] = useState(createTopBar);
  return (
    <div className="mx-auto min-h-dvh max-w-(--shell-width) pb-24 [--shell-width:var(--container-5xl)] bottom-bar-host">
      <TopBarContext value={bar}>
        {screen && (
          <TopBar
            title={screen.title}
            inPage={screen.inPage ?? false}
            attachLeading={bar.attachLeading}
            attachTrailing={bar.attachTrailing}
            attachTitle={bar.attachTitle}
          />
        )}
        <Outlet />
        <UpdateNotice />
        <Toasts toasts={toasts} />
        <BottomBar />
      </TopBarContext>
    </div>
  );
}
