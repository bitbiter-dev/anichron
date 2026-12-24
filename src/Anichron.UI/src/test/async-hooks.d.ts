declare module 'node:async_hooks' {
  export class AsyncLocalStorage<Store> {
    enterWith(store: Store): void;
    getStore(): Store | undefined;
  }
}
