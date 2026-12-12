export function todaysHeadline(at = new Date()) {
  return new Intl.DateTimeFormat('en-US', { month: 'long', day: 'numeric' }).format(at);
}

export const homeHeading = {
  level: 1,
  get name() {
    return todaysHeadline();
  },
} as const;
