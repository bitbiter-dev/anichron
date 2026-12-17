import { useState, type ReactNode } from 'react';
import { Button as AriaButton, ToggleButton } from 'react-aria-components';
import { contained, cropped, openingTiming, usePop } from '../shared/pop';
import { type Reaction, useReactions } from '../shared/reactions';
import { Alert } from '../shared/ui/Alert';
import { Button } from '../shared/ui/Button';
import { DayCircle } from '../shared/ui/DayCircle';
import { FormStatus } from '../shared/ui/FormStatus';
import { InfoButton } from '../shared/ui/InfoButton';
import { LeavingItem } from '../shared/ui/Leaving';
import { MemoryGrid, MemoryTile } from '../shared/ui/MemoryGrid';
import { Modal } from '../shared/ui/Modal';
import { loadedMotion } from '../shared/ui/motion-classes';
import { Skeleton } from '../shared/ui/Skeleton';
import { Toasts } from '../shared/ui/Toast';
import { createToasts } from '../shared/toasts';
import { PopFrame } from '../shared/ui/PopFrame';
import {
  HideIcon,
  ReactionIcon,
  ReactionSample,
  reactionButtonStyles,
} from '../shared/ui/ReactionIcons';
import { Select } from '../shared/ui/Select';
import { SelectionBar } from '../shared/ui/SelectControls';
import { Switch } from '../shared/ui/Switch';
import { TextField } from '../shared/ui/TextField';
import { TickMark } from '../shared/ui/TickMark';
import { stillSelecting, tileMemory } from './tiles';

export function Motion() {
  return (
    <div className="grid gap-6 rounded-card bg-surface-raised p-4 text-fg md:grid-cols-2">
      <TickReplay />
      <SwitchReplay />
      <SheetReplay />
      <RiseReplay />
      <DialogReplay />
      <NoticeReplay />
      <InfoSheet />
      <LoadedReplay />
      <PopReplay />
      <LandReplay />
      <LeavingReplay />
      <ToastReplay />
      <SelectionBarReplays />
      <ReactionReplay reaction="starred" motion="star" />
      <ReactionReplay reaction="liked" motion="like" />
      <HideReplay />
      <SampleReplay />
    </div>
  );
}

function Replay({
  motion,
  onReplay,
  children,
}: {
  motion: string;
  onReplay: () => void;
  children: ReactNode;
}) {
  return (
    <div className="flex flex-col gap-3">
      <div className="flex items-center justify-between gap-3">
        <h3 className="font-semibold">{motion}</h3>
        <Button variant="secondary" onPress={onReplay}>
          {`Replay ${motion}`}
        </Button>
      </div>
      {children}
    </div>
  );
}

function TickReplay() {
  const [selected, setSelected] = useState(true);
  return (
    <Replay
      motion="pop and shrink"
      onReplay={() => {
        setSelected(!selected);
      }}
    >
      <div className="flex items-center gap-3">
        <TickMark selected={selected} />
        <span>{selected ? 'Selected' : 'Not selected'}</span>
      </div>
    </Replay>
  );
}

function SwitchReplay() {
  const [on, setOn] = useState(true);
  return (
    <Replay
      motion="pop"
      onReplay={() => {
        setOn(!on);
      }}
    >
      <Switch isSelected={on} onChange={setOn}>
        Year change
      </Switch>
    </Replay>
  );
}

const kinds = [
  { id: 'crawl', text: 'Crawl' },
  { id: 'bursts', text: 'Burst detection' },
  { id: 'previews', text: 'Compact previews' },
];

function SheetReplay() {
  const [kind, setKind] = useState('bursts');
  return (
    <div className="flex flex-col gap-3">
      <h3 className="font-semibold">sheet</h3>
      <Select label="Kind" items={kinds} value={kind} onChange={setKind} />
    </div>
  );
}

function RiseReplay() {
  const [shown, setShown] = useState(0);
  return (
    <Replay
      motion="rise"
      onReplay={() => {
        setShown(shown + 1);
      }}
    >
      <div key={shown} className="flex flex-col gap-3">
        <TextField label="Password" value="" error="errors.required" />
        <Alert message="login.errors.invalidCredentials" />
        <FormStatus error="errors.rateLimited" retryIn={3} />
      </div>
    </Replay>
  );
}

function DialogReplay() {
  const [open, setOpen] = useState(false);
  const close = () => {
    setOpen(false);
  };
  return (
    <Replay
      motion="dialog sheet"
      onReplay={() => {
        setOpen(true);
      }}
    >
      <Modal
        isOpen={open}
        alert
        title="Remove /data/originals/mira?"
        onClose={close}
        buttons={{
          dismiss: 'Cancel',
          action: { label: 'Remove', variant: 'danger', onPress: close },
        }}
      >
        <p>The files in storage are not touched.</p>
      </Modal>
    </Replay>
  );
}

function NoticeReplay() {
  const [open, setOpen] = useState(false);
  const close = () => {
    setOpen(false);
  };
  return (
    <Replay
      motion="notice rise"
      onReplay={() => {
        setOpen(true);
      }}
    >
      <Modal
        isOpen={open}
        motion="rise"
        title="A new version is available"
        onClose={close}
        buttons={{ dismiss: 'Later', action: { label: 'Reload', onPress: close } }}
      />
    </Replay>
  );
}

function InfoSheet() {
  return (
    <div className="flex flex-col gap-3">
      <h3 className="font-semibold">info sheet</h3>
      <div className="flex items-center gap-3">
        <span>Hidden memories</span>
        <InfoButton label="What is this?">
          What you hide in a story is kept here, out of every story.
        </InfoButton>
      </div>
    </div>
  );
}

const loadedFolders = ['/data/originals/mira', '/data/originals/mira/old'];

function LoadedReplay() {
  const [loading, setLoading] = useState(false);
  return (
    <Replay
      motion="loaded fade"
      onReplay={() => {
        setLoading(!loading);
      }}
    >
      {loading ? (
        <div className="flex flex-col gap-4">
          {loadedFolders.map((folder) => (
            <div key={folder} className="flex flex-col gap-2">
              <Skeleton className="h-4 w-28 rounded-full" />
              <Skeleton className="h-3 w-20 rounded-full" />
            </div>
          ))}
        </div>
      ) : (
        <ul aria-label="Folders" className={`flex flex-col gap-4 ${loadedMotion}`}>
          {loadedFolders.map((folder) => (
            <li key={folder}>{folder}</li>
          ))}
        </ul>
      )}
    </Replay>
  );
}

const sky = `data:image/svg+xml,${encodeURIComponent(
  '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 4 3"><defs><linearGradient id="g" x2="0" y2="1"><stop offset="0" stop-color="#9cc3e6"/><stop offset="1" stop-color="#f1d3a5"/></linearGradient></defs><rect width="4" height="3" fill="url(#g)"/></svg>',
)}`;

function popFrames() {
  return {
    from: cropped({ x: 16, y: 48, width: 64, height: 64, radius: 32 }, { width: 4, height: 3 }),
    to: contained({ x: 0, y: 0, width: 288, height: 160, radius: 0 }, { width: 4, height: 3 }),
  };
}

function Popping() {
  const [frames] = useState(popFrames);
  const play = usePop(frames, openingTiming);
  return <PopFrame play={play} src={sky} />;
}

function PopReplay() {
  const [played, setPlayed] = useState(0);
  return (
    <Replay
      motion="opening pop"
      onReplay={() => {
        setPlayed(played + 1);
      }}
    >
      <div className="relative h-40 w-72 overflow-hidden rounded-field bg-player">
        <Popping key={played} />
      </div>
    </Replay>
  );
}

function LandReplay() {
  const [landed, setLanded] = useState(0);
  return (
    <Replay
      motion="landing"
      onReplay={() => {
        setLanded(landed + 1);
      }}
    >
      <DayCircle
        key={landed}
        unseen={false}
        landing={landed > 0}
        picture={<img src={sky} alt="" className="size-full thumbnail-crop object-cover" />}
      />
    </Replay>
  );
}

const leavingTiles = [1, 2, 3, 4, 5, 6].map((tile) => ({
  memory: { ...tileMemory, id: `design-leaving-${String(tile)}` },
  label: `Photo ${String(tile)}`,
}));

function LeavingReplay() {
  const [left, setLeft] = useState(false);
  const shown = left ? leavingTiles.filter((_, index) => index !== 1) : leavingTiles;
  return (
    <Replay
      motion="shrink and reflow"
      onReplay={() => {
        setLeft(!left);
      }}
    >
      <div className="w-72">
        <MemoryGrid>
          {shown.map(({ memory, label }, index) => (
            <LeavingItem key={memory.id} id={memory.id}>
              <MemoryTile
                selecting={stillSelecting(false, false)}
                index={index}
                memory={memory}
                label={label}
              />
            </LeavingItem>
          ))}
        </MemoryGrid>
      </div>
    </Replay>
  );
}

const olderToastShownMilliseconds = 1000;

function ToastReplay() {
  const [toasts] = useState(createToasts);
  return (
    <Replay
      motion="toast sheet and shrink"
      onReplay={() => {
        toasts.clear();
        const older = toasts.show({ message: 'password.changed' });
        toasts.show({
          message: 'story.hidden',
          action: { label: 'story.undo', onAction: () => undefined },
        });
        setTimeout(() => toasts.close(older), olderToastShownMilliseconds);
      }}
    >
      <p className="text-small text-fg-muted">
        Two toasts sheet up from the bottom; the older shrinks away and the other moves into its
        place.
      </p>
      <Toasts toasts={toasts} />
    </Replay>
  );
}

function SelectionBarReplays() {
  const [risen, setRisen] = useState(0);
  const [count, setCount] = useState(1);
  return (
    <>
      <Replay
        motion="action bar rise"
        onReplay={() => {
          setRisen(risen + 1);
        }}
      >
        <p className="text-small text-fg-muted">The bar rises in above the bottom bar.</p>
      </Replay>
      <Replay
        motion="count pop"
        onReplay={() => {
          setRisen(Math.max(risen, 1));
          setCount(count + 1);
        }}
      >
        <p className="text-small text-fg-muted">{`${String(count)} selected`}</p>
      </Replay>
      {risen > 0 && (
        <SelectionBar
          key={risen}
          selecting={stillSelecting(true, false, count)}
          label="hidden.unhideCount"
          onPress={() => undefined}
        />
      )}
    </>
  );
}

const onPlayer = 'flex w-fit rounded-full bg-player p-1 text-on-player';

function ReactionReplay({ reaction, motion }: { reaction: Reaction; motion: string }) {
  const reactions = useReactions(true);
  const [on, setOn] = useState(false);
  return (
    <Replay
      motion={motion}
      onReplay={() => {
        reactions.press(reaction, !on, setOn);
      }}
    >
      <span className={onPlayer}>
        <ToggleButton
          aria-label={motion}
          isSelected={on}
          onChange={(selected) => {
            reactions.press(reaction, selected, setOn);
          }}
          data-reacts
          className={reactionButtonStyles}
        >
          <ReactionIcon reaction={reaction} ref={reactions.attachIcon[reaction]} />
        </ToggleButton>
      </span>
    </Replay>
  );
}

function HideReplay() {
  const reactions = useReactions(true);
  const { attachEye } = reactions;
  return (
    <Replay
      motion="hide"
      onReplay={() => {
        reactions.hide(() => () => undefined);
      }}
    >
      <span className={onPlayer}>
        <AriaButton
          aria-label="hide"
          onPress={() => {
            reactions.hide(() => () => undefined);
          }}
          className={reactionButtonStyles}
        >
          <HideIcon ref={attachEye} />
        </AriaButton>
      </span>
    </Replay>
  );
}

function SampleReplay() {
  const [played, setPlayed] = useState(0);
  return (
    <Replay
      motion="reaction sample"
      onReplay={() => {
        setPlayed(played + 1);
      }}
    >
      <span className="flex w-fit rounded-field bg-player p-3">
        <ReactionSample key={played} plays />
      </span>
    </Replay>
  );
}
