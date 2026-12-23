import type { Client } from 'openapi-fetch';
import type { components, paths } from './generated/v1';
import {
  ProblemError,
  toProblem,
  unknownProblem,
  unreachableProblem,
  type Problem,
} from './problem';
import { createBackoff } from '../shared/backoff';
import { createChanges, onVisible } from '../shared/listen';
import type { TabMessage, Tabs } from './tabs';

type Schemas = components['schemas'];
export type LoginRequest = Schemas['LoginRequest'];
export type ChangePasswordRequest = Schemas['ChangePasswordRequest'];
export type User = Schemas['UserProfileResponse'];

export interface Call<T> {
  data?: T;
  error?: unknown;
  response: Response;
}

export async function noContent(sent: Promise<Omit<Call<unknown>, 'data'>>): Promise<Call<true>> {
  const { response, error } = await sent;
  return { data: response.ok || undefined, error, response };
}

type Answer<T> = { status?: number } & ({ ok: true; data: T } | { ok: false; problem: Problem });

export type Authorized = <T>(
  call: (init: { headers: { Authorization: string } }) => Promise<Call<T>>,
) => Promise<T>;

export class SessionNotRenewed extends ProblemError {}

export interface Session {
  restore(): Promise<void>;
  renewMedia(): Promise<void>;
  login(request: LoginRequest): Promise<void>;
  logout(): Promise<void>;
  changePassword(request: ChangePasswordRequest): Promise<void>;
  user: () => User | undefined;
  revise(user: User): void;
  isSignedIn: () => boolean;
  signedOut: () => boolean;
  onChange: (listener: () => void) => () => void;
  onUserChange: (listener: () => void) => () => void;
  watch(): () => void;
}

const renewAtShare = 0.8;

async function send<T>(call: () => Promise<Call<T>>): Promise<Answer<T>> {
  try {
    const { data, error, response } = await call();
    return data === undefined
      ? { ok: false, status: response.status, problem: toProblem(error, response) }
      : { ok: true, status: response.status, data };
  } catch (thrown) {
    return {
      ok: false,
      problem: thrown instanceof SyntaxError ? unknownProblem() : unreachableProblem(),
    };
  }
}

export function createSession(
  client: Client<paths>,
  tabs: Tabs,
): { session: Session; authorized: Authorized } {
  let accessToken = '';
  let user: User | undefined;
  let renewAt = Infinity;
  let mediaRenewed: boolean;
  let restored: Promise<void> | undefined;
  let refreshing: ReturnType<typeof sendRefresh> | undefined;
  const backoff = createBackoff({ firstSeconds: 5, longestSeconds: 300 });
  let signedOut = false;
  let timer: ReturnType<typeof setTimeout> | undefined;
  const changes = createChanges();
  const userChanges = createChanges();

  function wakeIn(milliseconds: number) {
    clearTimeout(timer);
    timer = setTimeout(() => void refresh(), milliseconds);
  }

  function hold(next: User | undefined) {
    const otherUser = next?.id !== user?.id;
    user = next;
    if (otherUser) userChanges.notify();
    changes.notify();
  }

  function open(session: Schemas['SessionResponse']) {
    const renewIn = session.expiresIn * 1000 * renewAtShare;
    accessToken = session.accessToken;
    renewAt = Date.now() + renewIn;
    mediaRenewed = false;
    backoff.reset();
    wakeIn(renewIn);
    hold(session.user);
  }

  function end() {
    clearTimeout(timer);
    accessToken = '';
    renewAt = Infinity;
    hold(undefined);
  }

  async function sendRefresh() {
    const answer = await send(() => client.POST('/api/v1/auth/refresh'));
    if (answer.ok) open(answer.data);
    else if (answer.status === 401) end();
    else if (accessToken) wakeIn(backoff.waitMilliseconds(answer.problem.retryAfterSeconds));
    return answer;
  }

  function refresh() {
    refreshing ??= tabs.exclusively(sendRefresh).finally(() => {
      refreshing = undefined;
    });
    return refreshing;
  }

  async function authorized<T>(
    call: (init: { headers: { Authorization: string } }) => Promise<Call<T>>,
  ) {
    const sentWith = accessToken;
    const withBearer = () =>
      send(() => call({ headers: { Authorization: `Bearer ${accessToken}` } }));
    let answer = await withBearer();
    if (answer.status === 401) {
      const renewed = accessToken === sentWith ? await refresh() : { ok: true as const };
      if (!renewed.ok) throw new SessionNotRenewed(renewed.problem);
      answer = await withBearer();
      if (answer.status === 401) end();
    }
    if (!answer.ok) throw new ProblemError(answer.problem);
    return answer.data;
  }

  function endOnServer() {
    return send(() =>
      tabs.exclusively(() =>
        client.POST('/api/v1/auth/logout', {
          headers: { Authorization: `Bearer ${accessToken}` },
        }),
      ),
    );
  }

  const dueToRenew = () => Date.now() > renewAt;

  function renewIfDue() {
    if (dueToRenew()) void refresh();
  }

  const onTabMessage: Record<TabMessage, () => void> = {
    'signed-in'() {
      restored = undefined;
      end();
    },
    'signed-out'() {
      signedOut = true;
      end();
    },
    'settings-changed': () => undefined,
  };

  const session: Session = {
    restore() {
      restored ??= refresh().then((answer) => {
        if (answer.ok || answer.status === 401) return;
        restored = undefined;
        throw new ProblemError(answer.problem);
      });
      return restored;
    },
    async renewMedia() {
      if (refreshing || dueToRenew()) await refresh();
      else if (!mediaRenewed) {
        await refresh();
        mediaRenewed = true;
      }
    },
    async login(body) {
      const answer = await tabs.exclusively(() =>
        send(() => client.POST('/api/v1/auth/login', { body })),
      );
      if (!answer.ok) throw new ProblemError(answer.problem);
      signedOut = false;
      open(answer.data);
      tabs.announce('signed-in');
    },
    async logout() {
      signedOut = true;
      if ((await endOnServer()).status === 401 && (await refresh()).ok) await endOnServer();
      end();
      tabs.announce('signed-out');
    },
    async changePassword(body) {
      open(
        await authorized((init) =>
          tabs.exclusively(() => client.POST('/api/v1/users/me/password', { ...init, body })),
        ),
      );
      tabs.announce('signed-in');
    },
    user: () => user,
    revise(next) {
      if (next.id === user?.id) hold(next);
    },
    isSignedIn: () => user !== undefined,
    signedOut: () => signedOut,
    onChange: changes.subscribe,
    onUserChange: userChanges.subscribe,
    watch() {
      const stopRenewing = onVisible(renewIfDue);
      const stopListening = tabs.listen((message) => {
        onTabMessage[message]();
      });
      return () => {
        stopRenewing();
        stopListening();
      };
    },
  };
  return { session, authorized };
}
