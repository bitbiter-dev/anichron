export const homeHeading = () =>
  ({
    level: 1,
    name: new Intl.DateTimeFormat('en-US', { month: 'long', day: 'numeric' }).format(new Date()),
    exact: true,
  }) as const;
