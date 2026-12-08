import { domAnimation, LazyMotion, m } from 'motion/react';
import type { ReactNode } from 'react';
import { Button } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import { type StackOptions, type StackScreen, useStack } from '../use-stack';
import { Button as TextButton } from './Button';
import { Card } from './Card';

interface StackProps extends StackOptions {
  heading: ReactNode;
  top?: ReactNode;
  showAll: string;
  children: ReactNode;
}

type ViewProps = StackProps & StackScreen;

const views = { list: List, stacked: Stacked, expanded: Expanded };

export function Stack(props: StackProps) {
  const { mode, ...stack } = useStack(props);
  const View = views[mode];
  return <View {...props} mode={mode} {...stack} />;
}

function Heading({ children }: { children: ReactNode }) {
  return <div className="flex min-h-11 items-center justify-between gap-3">{children}</div>;
}

function List({ heading, children }: ViewProps) {
  return (
    <>
      <Heading>{heading}</Heading>
      {children}
    </>
  );
}

function Stacked({ heading, top, showAll, stackRef, expand, more }: ViewProps) {
  const { t } = useTranslation();
  return (
    <>
      <Heading>{heading}</Heading>
      <Button
        aria-label={showAll}
        ref={stackRef}
        onPress={expand}
        className="relative flex w-full flex-col gap-2 rounded-card pb-4 text-left outline-none focus-visible:focus-ring"
      >
        <div aria-hidden className="relative z-[2]">
          {top}
        </div>
        <Card aria-hidden padded={false} className="absolute inset-x-3 bottom-2 z-[1] h-6" />
        <Card aria-hidden padded={false} className="absolute inset-x-6 bottom-0 h-6" />
        <span aria-hidden className="relative z-[2] self-center text-small text-fg-muted">
          {t('stack.more', { count: more })}
        </span>
      </Button>
    </>
  );
}

function Expanded({ heading, children, showLessRef, collapse, fanOut }: ViewProps) {
  const { t } = useTranslation();
  return (
    <>
      <Heading>
        {heading}
        <TextButton variant="secondary" ref={showLessRef} onPress={collapse}>
          {t('stack.showLess')}
        </TextButton>
      </Heading>
      <LazyMotion features={domAnimation} strict>
        <m.div {...fanOut}>{children}</m.div>
      </LazyMotion>
    </>
  );
}
