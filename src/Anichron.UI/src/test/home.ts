export function todaysHeadline() {
  return new Intl.DateTimeFormat('en-US', { month: 'long', day: 'numeric' }).format(new Date());
}

export const homeHeading = {
  level: 1,
  get name() {
    return todaysHeadline();
  },
} as const;
