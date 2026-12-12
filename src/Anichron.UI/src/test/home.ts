const months = Array.from({ length: 12 }, (_, month) =>
  new Intl.DateTimeFormat('en-US', { month: 'long', timeZone: 'UTC' }).format(
    Date.UTC(2000, month, 1),
  ),
);

export const homeHeadline = new RegExp(`^(${months.join('|')}) \\d{1,2}$`);

export const homeHeading = { level: 1, name: homeHeadline } as const;
