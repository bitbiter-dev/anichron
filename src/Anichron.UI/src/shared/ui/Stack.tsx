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

export const stackStyles =
  'group relative flex w-full flex-col gap-2 rounded-card text-left outline-none';

const edgeStyles = 'absolute h-6 border border-border/25 [clip-path:inset(1rem_-2rem_-2rem_-2rem)]';

export function StackFace({ top, more }: { top: ReactNode; more: number }) {
  const { t } = useTranslation();
  return (
    <>
      <div aria-hidden className="relative pb-4">
        <div className="relative z-[2] rounded-card group-has-data-focus-visible:focus-ring">
          {top}
        </div>
        <Card padded={false} className={`${edgeStyles} inset-x-3 bottom-2 z-[1]`} />
        <Card padded={false} className={`${edgeStyles} inset-x-6 bottom-0`} />
      </div>
      <span aria-hidden className="self-center text-small text-fg-muted">
        {t('stack.more', { count: more })}
      </span>
    </>
  );
}

function Stacked({ heading, top, showAll, stackRef, expand, more }: ViewProps) {
  return (
    <>
      <Heading>{heading}</Heading>
      <div className={stackStyles}>
        <StackFace top={top} more={more} />
        <Button
          aria-label={showAll}
          ref={stackRef}
          onPress={expand}
          className="absolute inset-0 z-[3] rounded-card outline-none"
        />
      </div>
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
