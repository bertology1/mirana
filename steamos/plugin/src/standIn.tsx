import { Component, memo, type ComponentType, type ReactElement, type ReactNode } from 'react';
import type { Health } from './health';

/**
 * Our screens stand where Steam's were, and other plugins change Steam's (SteamGridDB's square artwork does, on Home and in the Library).
 * They use Decky's helpers: put another function in an element's `type`, or a copy of what was there, and look for Steam's parts in what
 * comes out. In ours they find nothing, and an error there is above our own Guard: the whole page goes. So ours can't be changed:
 * what's written to it is ignored, without an error, and a copy of it still draws our screen.
 */

/** What index.tsx hears about a screen of ours that stands in Steam's place. */
export interface Watch { called(): void; up(untouched: boolean): void }
export interface ScreenProps { steamScreen: ReactNode; health: Health; watch: Watch }

/** Decky's helper marks what it changes, once per change; a second mark on the same function would be an error. */
function markable<T extends object>(target: T): T {
  const text = target.toString;
  Object.defineProperty(target, 'toString', { get: () => text, set() {} });
  Object.defineProperty(target, '__deckyOrig', { get: () => undefined, set() {}, configurable: true });
  return target;
}
const fixed = (type: unknown): PropertyDescriptor => ({ get: () => type, set() {}, enumerable: true });

/** The same element, with a type that stays. */
export function locked(element: ReactElement): ReactElement {
  return Object.create(Object.prototype, { ...Object.getOwnPropertyDescriptors(element), type: fixed(element.type) });
}

/** Tells whether React draws our screen from our own component, or another plugin got in between. */
class Own extends Component<{ self: unknown; watch: Watch; children: ReactNode }> {
  componentDidMount() { this.look(); }
  componentDidUpdate() { this.look(); }
  private look() {
    let at = (this as any)._reactInternals;
    if (!at) return this.props.watch.up(true); // can't tell with this version of React
    for (let i = 0; i < 3 && at; i++) { at = at.return; if (at?.type === this.props.self) return this.props.watch.up(true); }
    this.props.watch.up(false);
  }
  render() { return this.props.children; }
}

export function standIn(Inner: ComponentType<{ steamScreen: ReactNode; health: Health }>): ComponentType<ScreenProps> {
  const Draw = markable(({ watch, ...rest }: ScreenProps) => <Own self={Page} watch={watch}><Inner {...rest} /></Own>);
  const Screen = markable(memo(Draw));
  Object.defineProperty(Screen, 'type', fixed(Draw));
  const Page = markable((props: ScreenProps) => { props.watch.called(); return locked(<Screen {...props} />); });
  // `{...Page}`, the copy Decky's wrapReactType makes, is what React calls a lazy component, and resolves to the screen.
  return Object.assign(Page, { $$typeof: Symbol.for('react.lazy'), _payload: null, _init: () => Screen });
}
