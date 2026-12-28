// A row that just changed lights up for a moment, so a change made by a click (the visitor's or the guided fix's) is
// seen where it happened. An action on the row, `{@attach fromAction(flash, () => ({ value, tone }))}`, tints it whenever `value`
// changes, never on the first render, and not at all with animation effects off. The tint is a layer over the row
// ([data-flash]::after in tokens.css) whose opacity is animated, which the compositor does without repainting the row.
import { reducedMotion } from '../motion.ts';

export interface FlashOptions {
  /** What the row shows; a change of it lights the row. */
  value: unknown;
  /** The colour of the light: the accent for a switch, green for a fixed problem. */
  tone?: 'accent' | 'ok';
}

export function flash(node: HTMLElement, options: FlashOptions) {
  let last = options.value;
  node.toggleAttribute('data-flash', true);
  return {
    update(next: FlashOptions) {
      if (Object.is(next.value, last)) return;
      last = next.value;
      if (reducedMotion()) return;
      node.style.setProperty('--flash-tone', `var(--${next.tone ?? 'accent'})`);
      try {
        node.animate([{ opacity: 0 }, { opacity: 1, offset: 0.18 }, { opacity: 0 }], {
          duration: 900,
          easing: 'ease-out',
          pseudoElement: '::after',
        });
      } catch {
        // A browser without animations of pseudo-elements shows the change without the light.
      }
    },
  };
}
