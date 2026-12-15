import { useState, type ReactNode } from 'react';
import { contained, cropped, openingTiming, usePop } from '../shared/pop';
import { Alert } from '../shared/ui/Alert';
import { Button } from '../shared/ui/Button';
import { DayCircle } from '../shared/ui/DayCircle';
import { FormStatus } from '../shared/ui/FormStatus';
import { PopFrame } from '../shared/ui/PopFrame';
import { RadioList } from '../shared/ui/RadioList';
import { Select } from '../shared/ui/Select';
import { Switch } from '../shared/ui/Switch';
import { TextField } from '../shared/ui/TextField';

export function Motion() {
  return (
    <div className="grid gap-6 rounded-card bg-surface-raised p-4 text-fg md:grid-cols-2">
      <TickReplay />
      <SwitchReplay />
      <SheetReplay />
      <RiseReplay />
      <PopReplay />
      <LandReplay />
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

const languages = [
  { value: 'system', label: 'System (English)' },
  { value: 'en', label: 'English' },
  { value: 'de', label: 'Deutsch' },
] as const;

type Language = (typeof languages)[number]['value'];

const nextLanguage: Record<Language, Language> = { system: 'en', en: 'de', de: 'system' };

function TickReplay() {
  const [chosen, setChosen] = useState<Language>('system');
  return (
    <Replay
      motion="shrink, then pop"
      onReplay={() => {
        setChosen(nextLanguage[chosen]);
      }}
    >
      <RadioList label="Language" options={languages} value={chosen} onChange={setChosen} />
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
