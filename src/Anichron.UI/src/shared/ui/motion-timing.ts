import { reducesMotion } from '../reduced-motion';
import { declarations } from './contrast';
import tokens from './tokens.css?raw';

type Bezier = [number, number, number, number];

function rootOf(css: string, from: number) {
  const start = css.indexOf(':root {', from);
  return declarations(css.slice(start, css.indexOf('}', start)));
}

export function tokenTiming(css: string, reduced: boolean) {
  const full = rootOf(css, 0);
  const less = reduced ? rootOf(css, css.indexOf('(prefers-reduced-motion: reduce)')) : full;
  const value = (name: string) => {
    const declared = less.get(name) ?? full.get(name);
    if (declared === undefined) throw new Error(`--${name} is not declared in tokens.css`);
    return declared.replace(/\s+/g, ' ').replace('( ', '(').replace(' )', ')');
  };
  const milliseconds = (name: string) => {
    const duration = /^([\d.]+)(m?)s$/.exec(value(name));
    if (!duration) throw new Error(`--${name} is ${value(name)}, not a duration`);
    return Number(duration[1]) * (duration[2] ? 1 : 1000);
  };
  return {
    number: (name: string) => Number(value(name)),
    milliseconds,
    seconds: (name: string) => milliseconds(name) / 1000,
    easing: value,
    bezier: (name: string) => {
      const bezier = /^cubic-bezier\(([^)]+)\)$/.exec(value(name));
      if (!bezier) throw new Error(`--${name} is ${value(name)}, not a cubic-bezier()`);
      return (bezier[1] as string).split(',').map(Number) as Bezier;
    },
  };
}

export function motionTiming() {
  return tokenTiming(tokens, reducesMotion());
}
