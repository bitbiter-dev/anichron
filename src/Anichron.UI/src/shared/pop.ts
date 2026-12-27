import { type CSSProperties, useState } from 'react';
import { motionTiming } from './ui/motion-timing';

export interface Box {
  x: number;
  y: number;
  width: number;
  height: number;
  radius: number;
}

export interface Size {
  width: number;
  height: number;
}

export interface Frame {
  box: Box;
  picture: Size;
}

export const cardRadius = 24;

export interface PopTiming {
  duration: number;
  easing: string;
}

export function openingTiming(): PopTiming {
  const timing = motionTiming();
  return {
    duration: timing.milliseconds('duration-story-pop'),
    easing: timing.easing('ease-story-pop'),
  };
}

export function closingTiming(): PopTiming {
  const timing = motionTiming();
  return {
    duration: timing.milliseconds('duration-story-close'),
    easing: timing.easing('ease-story-pop'),
  };
}

export function screenOf(): Box {
  return { x: 0, y: 0, width: window.innerWidth, height: window.innerHeight, radius: 0 };
}

export function placedOf(element: Element): Box {
  const { x, y, width, height } = element.getBoundingClientRect();
  const drawn = (element as HTMLElement).offsetWidth;
  const radius = parseFloat(getComputedStyle(element).borderTopLeftRadius) || 0;
  return { x, y, width, height, radius: drawn ? (radius * width) / drawn : radius };
}

function token(name: string) {
  return motionTiming().number(name);
}

function scaled({ width, height }: Size, by: number): Size {
  return { width: width * by, height: height * by };
}

export function sizeOf(width: number | null | undefined, height: number | null | undefined) {
  return width && height ? { width, height } : null;
}

export function hasArea({ width, height }: Size) {
  return width > 0 && height > 0;
}

export function pictureOf(image: HTMLImageElement | null, box: Box): Size {
  return (
    sizeOf(image?.naturalWidth, image?.naturalHeight) ?? { width: box.width, height: box.height }
  );
}

export function cropped(box: Box, picture: Size): Frame {
  const covers = Math.max(box.width / picture.width, box.height / picture.height);
  return { box, picture: scaled(picture, covers / token('crop-thumbnail')) };
}

export function contained(box: Box, picture: Size): Frame {
  return {
    box,
    picture: scaled(picture, Math.min(box.width / picture.width, box.height / picture.height)),
  };
}

export function pressed({ x, y, width, height, radius }: Box): Box {
  const by = token('scale-pressed');
  return {
    x: x + (width * (1 - by)) / 2,
    y: y + (height * (1 - by)) / 2,
    width: width * by,
    height: height * by,
    radius: radius * by,
  };
}

function px(value: number) {
  return `${String(value)}px`;
}

function boxFrame({ x, y, width, height, radius }: Box): Keyframe {
  return {
    left: px(x),
    top: px(y),
    width: px(width),
    height: px(height),
    borderRadius: px(Math.min(radius, width / 2, height / 2)),
  };
}

function pictureFrame({ width, height }: Size): Keyframe {
  return { width: px(width), height: px(height) };
}

export function placeOf({ x, y, width, height, radius }: Box) {
  return { left: x, top: y, width, height, borderRadius: radius };
}

export function pop(
  frame: HTMLElement,
  { from, to }: { from: Frame; to: Frame },
  timing: PopTiming,
  done: () => void,
) {
  const options: KeyframeAnimationOptions = { ...timing, fill: 'forwards' };
  const box = frame.animate([boxFrame(from.box), boxFrame(to.box)], options);
  const picture = (frame.firstElementChild as HTMLElement).animate(
    [pictureFrame(from.picture), pictureFrame(to.picture)],
    options,
  );
  box.onfinish = done;
  return () => {
    box.cancel();
    picture.cancel();
  };
}

export function usePop(
  frames: { from: Frame; to: Frame },
  timing: () => PopTiming,
  done: () => void = () => undefined,
) {
  const [play] = useState(() => (frame: HTMLDivElement) => pop(frame, frames, timing(), done));
  return play;
}

export function thumbnailOf(away?: boolean, landing?: boolean) {
  const style: CSSProperties | undefined = away ? { visibility: 'hidden' } : undefined;
  return { style, 'data-landing': landing || undefined };
}
