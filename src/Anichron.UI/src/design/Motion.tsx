import { useRef, useState, type ReactNode } from 'react';
import { Alert } from '../shared/ui/Alert';
import { Button } from '../shared/ui/Button';
import { FormStatus } from '../shared/ui/FormStatus';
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
];

function TickReplay() {
  const [chosen, setChosen] = useState(0);
  return (
    <Replay
      motion="shrink, then pop"
      onReplay={() => {
        setChosen((chosen + 1) % languages.length);
      }}
    >
      <RadioList
        label="Language"
        options={languages}
        value={languages[chosen]?.value ?? 'system'}
        onChange={(value) => {
          setChosen(languages.findIndex((language) => language.value === value));
        }}
      />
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
        Year transition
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
  const select = useRef<HTMLDivElement>(null);
  return (
    <Replay
      motion="sheet"
      onReplay={() => {
        select.current?.querySelector('button')?.click();
      }}
    >
      <div ref={select}>
        <Select label="Kind" items={kinds} value={kind} onChange={setKind} />
      </div>
    </Replay>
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
