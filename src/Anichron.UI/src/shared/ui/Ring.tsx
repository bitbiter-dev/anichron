export function Ring({ className }: { className: string }) {
  return (
    <span
      aria-hidden
      className={`pointer-events-none absolute loading-ring rounded-full border-2 border-accent border-t-transparent ${className}`}
    />
  );
}
