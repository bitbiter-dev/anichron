import { createContext, useContext, useState } from 'react';

export interface Returns {
  left: (id: string) => void;
  returning: (id: string) => boolean;
}

export function createReturns(): Returns {
  const gone = new Set<string>();
  return {
    left: (id) => {
      gone.add(id);
    },
    returning: (id) => gone.has(id),
  };
}

const outside = createReturns();

export const ReturnsContext = createContext<Returns>(outside);

export function useOuterReturns() {
  const parent = useContext(ReturnsContext);
  const [own] = useState(createReturns);
  const outer = parent === outside;
  return { returns: outer ? own : parent, outer };
}

export function useEntering<From>(id: string, from: From, present: boolean) {
  const returns = useContext(ReturnsContext);
  const [returning] = useState(() => returns.returning(id));
  if (!present) returns.left(id);
  return returning ? from : false;
}
