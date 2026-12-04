/**
 * Unified controller + keyboard input. Screens subscribe with useAction();
 * only the top-most subscriber receives actions so overlays capture input.
 */
import { useEffect, useRef } from 'react';

export type Action =
  | 'up' | 'down' | 'left' | 'right'
  | 'a' | 'b' | 'x' | 'y'
  | 'lb' | 'rb' | 'start' | 'select';

type Handler = (a: Action) => void;
const stack: { id: number; handler: { current: Handler } }[] = [];
let nextId = 1;

function dispatch(a: Action): void {
  stack[stack.length - 1]?.handler.current(a);
}

/** Register a handler while `active` is true. Later registrations take priority. */
export function useAction(handler: Handler, active = true): void {
  const ref = useRef(handler);
  ref.current = handler;
  useEffect(() => {
    if (!active) return;
    const entry = { id: nextId++, handler: ref };
    stack.push(entry);
    return () => {
      const i = stack.findIndex((e) => e.id === entry.id);
      if (i >= 0) stack.splice(i, 1);
    };
  }, [active]);
}

// ---------- keyboard ----------
const KEYMAP: Record<string, Action> = {
  ArrowUp: 'up', ArrowDown: 'down', ArrowLeft: 'left', ArrowRight: 'right',
  w: 'up', s: 'down', a: 'left', d: 'right',
  Enter: 'a', ' ': 'a', Escape: 'b', Backspace: 'b',
  x: 'x', y: 'y', q: 'lb', e: 'rb', Tab: 'start', '+': 'start', '-': 'select',
};
window.addEventListener('keydown', (ev) => {
  const a = KEYMAP[ev.key] ?? KEYMAP[ev.key.toLowerCase()];
  if (!a) return;
  ev.preventDefault();
  dispatch(a);
});

// ---------- gamepad (XInput / standard mapping) ----------
// Standard mapping indices: 0 A, 1 B, 2 X, 3 Y, 4 LB, 5 RB, 8 View, 9 Menu, 12-15 D-pad.
const BUTTONS: [number, Action][] = [
  [0, 'a'], [1, 'b'], [2, 'x'], [3, 'y'], [4, 'lb'], [5, 'rb'],
  [8, 'select'], [9, 'start'], [12, 'up'], [13, 'down'], [14, 'left'], [15, 'right'],
];
const DIRECTIONS = new Set<Action>(['up', 'down', 'left', 'right']);
const REPEAT_DELAY = 380;
const REPEAT_RATE = 90;
const DEADZONE = 0.55;
const held = new Map<Action, number>(); // action -> next fire time

function pollGamepads(now: number): void {
  const pressed = new Set<Action>();
  for (const gp of navigator.getGamepads?.() ?? []) {
    if (!gp) continue;
    for (const [i, a] of BUTTONS) if (gp.buttons[i]?.pressed) pressed.add(a);
    const [lx = 0, ly = 0] = gp.axes;
    if (lx < -DEADZONE) pressed.add('left');
    if (lx > DEADZONE) pressed.add('right');
    if (ly < -DEADZONE) pressed.add('up');
    if (ly > DEADZONE) pressed.add('down');
  }
  for (const a of pressed) {
    const next = held.get(a);
    if (next === undefined) {
      dispatch(a);
      held.set(a, now + REPEAT_DELAY);
    } else if (DIRECTIONS.has(a) && now >= next) {
      dispatch(a);
      held.set(a, now + REPEAT_RATE);
    }
  }
  for (const a of [...held.keys()]) if (!pressed.has(a)) held.delete(a);
  requestAnimationFrame(pollGamepads);
}
requestAnimationFrame(pollGamepads);
