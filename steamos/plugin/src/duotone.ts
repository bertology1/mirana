/**
 * The Windows app's backdrop colours (#121, GameAtlas.Core/Art/Duotone.cs): each pixel's brightness becomes a place on the line between
 * a dark and a light colour taken from the game's own art. Nearly black-and-white art gets the Atlas pair.
 */
export type Rgb = [number, number, number];
export interface Pair { dark: Rgb; light: Rgb }

const LUM: Rgb = [0.2126, 0.7152, 0.0722];
/** Behind the text, at its lightest. */
const SCRIM: Rgb = [4 / 255, 5 / 255, 7 / 255];
const SCRIM_ALPHA = 0.45;
const BINS = 36;

const linear = (v: number) => (v <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4);
const luminance = (c: Rgb) => c.reduce((sum, v, i) => sum + LUM[i] * linear(v), 0);
/** White text on this highlight, under the scrim. */
export const textContrast = (light: Rgb) =>
  1.05 / (luminance(light.map((v, i) => SCRIM_ALPHA * SCRIM[i] + (1 - SCRIM_ALPHA) * v) as Rgb) + 0.05);
/** Darker, in the same hue, until white text over it can be read. */
export function capForText(light: Rgb): Rgb {
  let scale = 1;
  let capped = light;
  while (textContrast(capped) < 4.5 && scale > 0.2) { scale -= 0.02; capped = light.map((v) => v * scale) as Rgb; }
  return capped;
}
export const ATLAS: Pair = { dark: [0.0235, 0.0706, 0.102], light: capForText([61 / 255, 219 / 255, 196 / 255]) };

function hsv(r: number, g: number, b: number): [number, number, number] {
  const max = Math.max(r, g, b);
  const d = max - Math.min(r, g, b);
  const h = !d ? 0 : max === r ? 60 * (((g - b) / d + 6) % 6) : max === g ? 60 * ((b - r) / d + 2) : 60 * ((r - g) / d + 4);
  return [h, max ? d / max : 0, max];
}
function fromHsv(h: number, s: number, v: number): Rgb {
  const at = (n: number) => { const k = (n + h / 60) % 6; return v - v * s * Math.max(0, Math.min(k, 4 - k, 1)); };
  return [at(5), at(3), at(1)];
}
const clamp = (v: number, low: number, high: number) => Math.min(high, Math.max(low, v));

/** The pair for a small copy of the art, as RGBA bytes. */
export function pairFor(px: ArrayLike<number>): Pair {
  const bins = () => new Array<number>(BINS).fill(0);
  const [bright, brightSat, shadow, shadowSat] = [bins(), bins(), bins(), bins()];
  const count = Math.floor(px.length / 4);
  let saturation = 0;
  for (let i = 0; i < count; i++) {
    const [h, s, v] = hsv(px[i * 4] / 255, px[i * 4 + 1] / 255, px[i * 4 + 2] / 255);
    saturation += s;
    const bin = Math.floor((h / 360) * BINS) % BINS;
    if (v >= 0.35) { bright[bin] += s * s * v; brightSat[bin] += s * s * v * s; }
    if (v < 0.6) { shadow[bin] += s * (1 - v); shadowSat[bin] += s * (1 - v) * s; }
  }
  const peak = (list: number[]) => list.indexOf(Math.max(...list));
  const light = peak(bright);
  if (!count || saturation / count < 0.12 || bright[light] <= 0) return ATLAS;
  const dark = shadow[peak(shadow)] > 0 ? peak(shadow) : light;
  const hue = (bin: number) => ((bin + 0.5) * 360) / BINS;
  return {
    light: capForText(fromHsv(hue(light), clamp(brightSat[light] / bright[light], 0.55, 0.8), 1)),
    dark: fromHsv(hue(dark), shadow[dark] > 0 ? clamp(shadowSat[dark] / shadow[dark], 0.45, 0.7) : 0.6, 0.12),
  };
}

/** For feColorMatrix. */
export const matrix = ({ dark, light }: Pair): string =>
  [...dark.map((d, i) => [...LUM.map((l) => l * (light[i] - d)), 0, d]), [0, 0, 0, 1, 0]].flat().map((v) => +v.toFixed(4)).join(' ');
