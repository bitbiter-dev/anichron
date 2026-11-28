import { useNavigate } from '@tanstack/react-router';
import { useState, useSyncExternalStore } from 'react';
import { createToday } from './today';

export function useToday() {
  const navigate = useNavigate();
  const [today] = useState(() =>
    createToday(() =>
      navigate({
        // Stryker disable next-line StringLiteral
        to: '.',
        search: (current) => ({ ...current, earlier: undefined }),
        replace: true,
      }),
    ),
  );
  return useSyncExternalStore(today.subscribe, today.today);
}
