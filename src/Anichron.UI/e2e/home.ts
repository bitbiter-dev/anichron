import { todaysHeadline } from '../src/test/home';

export const homeHeading = () => ({ level: 1, name: todaysHeadline(), exact: true }) as const;
