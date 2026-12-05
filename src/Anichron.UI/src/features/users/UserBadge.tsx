export function UserBadge({ children }: { children: string }) {
  return (
    <span className="rounded-full border border-border px-2 text-small text-fg-muted">
      {children}
    </span>
  );
}
