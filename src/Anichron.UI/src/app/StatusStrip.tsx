export function StatusStrip() {
  const strip = 'h-[env(safe-area-inset-top)]';
  return (
    <>
      <div aria-hidden className={strip} />
      <div
        aria-hidden
        data-testid="status-strip"
        className={`fixed inset-x-0 top-0 z-10 bg-surface ${strip}`}
      />
    </>
  );
}
