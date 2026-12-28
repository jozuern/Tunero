// "Watch Tunero fix it": a cursor clicks through the plan of lib/autoplay.ts on the real buttons of the Tunero window,
// page by page and through the window that asks before each change, so the visitor sees the clicks the app needs and the
// desktop answering them. It moves like a hand:
// quick over a long way and settling on short ones, a moment on the button (which shows its hover state) before it
// presses it, the page gliding to what comes next, and a caption naming the step. Any key or click of the visitor
// stops it where it is. Under reduced motion the same changes apply at once, without the cursor.
import { autoplayPlan, sheetClose, sheetGo } from '../lib/autoplay.ts';
import type { DesktopStore } from './store.svelte.ts';
import { reducedMotion } from './motion.ts';
import { click } from './sound.ts';

const wait = (ms: number) => new Promise((resolve) => setTimeout(resolve, ms));

/** How long the cursor rests on a button before it presses it, and how long it lets the answer play after the press. */
const rhythm = {
  button: { dwell: 180, after: 260 },
  /** One of several ticks in a row. */
  tick: { dwell: 60, after: 60 },
  /** The window that asks: long enough to see what it lists. */
  ask: { dwell: 700, after: 0 },
  /** Its result, with what people will notice. */
  result: { dwell: 900, after: 240 },
  /** Both from the second time on: the visitor knows the window by then. */
  askAgain: { dwell: 260, after: 0 },
  resultAgain: { dwell: 420, after: 160 },
};
/** After a page change, before the cursor moves on: the page is seen first. */
const pageSettle = 280;

const arrow = `<svg viewBox="0 0 24 24" width="28" height="28" aria-hidden="true"><path d="M5 2.5v17.2l4.3-4.1 2.9 6.6 3-1.3-2.9-6.5h6.1z" fill="#fff" stroke="#000" stroke-width="1.2" stroke-linejoin="round"/></svg>`;

type Point = { x: number; y: number };

/** Where the cursor aims on an element: a switch by its track (at the left of its label), anything else in the middle. */
function aim(target: Element): Point {
  const rect = target.getBoundingClientRect();
  const x = target.matches('label') ? rect.left + Math.min(20, rect.width / 2) : rect.left + rect.width / 2;
  return { x, y: rect.top + rect.height / 2 };
}

function makeCursor(from: Point) {
  const element = document.createElement('div');
  element.className = 'guide-cursor';
  element.innerHTML = arrow;
  document.body.append(element);
  let at = from;
  element.style.transform = `translate(${at.x}px, ${at.y}px)`;
  element.animate([{ opacity: 0 }, { opacity: 1 }], { duration: 240 });
  return {
    async moveTo(target: Element) {
      const to = aim(target);
      const distance = Math.hypot(to.x - at.x, to.y - at.y);
      if (distance < 1) return;
      // Like a hand: the time grows with the logarithm of the distance (Fitts), so long moves are quick and short ones
      // still take a moment. The path bows a little to one side, as a wrist turns.
      const duration = Math.min(760, 200 + 100 * Math.log2(1 + distance / 60));
      const bow = { x: (to.y - at.y) * 0.1, y: -(to.x - at.x) * 0.1 };
      const frames = [0, 0.25, 0.5, 0.75, 1].map((t) => {
        const lift = 4 * t * (1 - t);
        return { transform: `translate(${at.x + (to.x - at.x) * t + bow.x * lift}px, ${at.y + (to.y - at.y) * t + bow.y * lift}px)` };
      });
      const animation = element.animate(frames, { duration, easing: 'cubic-bezier(0.35, 0, 0.15, 1)', fill: 'forwards' });
      await animation.finished.catch(() => {});
      at = to;
    },
    /** Rests on the button, which shows its hover state meanwhile. */
    async hover(target: Element, ms: number) {
      target.toggleAttribute('data-guide-hover', true);
      await wait(ms);
    },
    /** Presses: the cursor and the button dip, and a ring spreads from the point. */
    async press(target: Element) {
      click();
      const ring = document.createElement('span');
      ring.className = 'guide-click';
      ring.style.transform = `translate(${at.x}px, ${at.y}px)`;
      document.body.append(ring);
      ring.animate(
        [
          { opacity: 0.9, transform: `translate(${at.x}px, ${at.y}px) scale(0.3)` },
          { opacity: 0, transform: `translate(${at.x}px, ${at.y}px) scale(1.6)` },
        ],
        { duration: 620, easing: 'cubic-bezier(0.2, 0.7, 0.2, 1)' },
      ).onfinish = () => ring.remove();
      target.animate([{ scale: '1' }, { scale: '0.95' }, { scale: '1' }], { duration: 180, easing: 'ease-out' });
      // The arrow dips around its tip; scaling the cursor itself would scale its position on the page too.
      const arrowElement = element.firstElementChild as SVGElement;
      arrowElement.animate([{ transform: 'scale(1)' }, { transform: 'scale(0.82)' }, { transform: 'scale(1)' }], { duration: 160 });
      // The click lands at the bottom of the dip.
      await wait(80);
      target.toggleAttribute('data-guide-hover', false);
    },
    remove() {
      element.animate([{ opacity: 1 }, { opacity: 0 }], { duration: 300, fill: 'forwards' }).onfinish = () => element.remove();
    },
  };
}

/** True when what is on screen at the cursor's aim on `element` is `element` itself, not a notification over it. */
function uncovered(element: Element) {
  const point = aim(element);
  const hit = document.elementFromPoint(point.x, point.y);
  return hit !== null && (hit === element || element.contains(hit));
}

/**
 * Glides the Tunero page so `element` is in view and not under a notification, without moving the window frame;
 * resolves when it is there.
 */
async function reveal(element: Element) {
  const page = element.closest('.content');
  if (!page) return;
  const rect = element.getBoundingClientRect();
  const box = page.getBoundingClientRect();
  if (rect.top >= box.top + 24 && rect.bottom <= box.bottom - 24 && uncovered(element)) return;
  const start = page.scrollTop;
  const end = Math.max(0, Math.min(page.scrollHeight - page.clientHeight, start + rect.top - box.top - box.height / 3));
  const duration = 420;
  const begun = performance.now();
  await new Promise<void>((resolve) => {
    const step = (now: number) => {
      const t = Math.min(1, (now - begun) / duration);
      const eased = t < 0.5 ? 4 * t * t * t : 1 - Math.pow(-2 * t + 2, 3) / 2;
      page.scrollTop = start + (end - start) * eased;
      if (t < 1) requestAnimationFrame(step);
      else resolve();
    };
    requestAnimationFrame(step);
  });
}

async function find(selector: string, tries = 20): Promise<HTMLElement | null> {
  for (let i = 0; i < tries; i++) {
    const element = document.querySelector<HTMLElement>(`[data-window="tunero"] ${selector}`);
    if (element) return element;
    await wait(50);
  }
  return null;
}

export async function playGuide(store: DesktopStore, from: Point) {
  if (store.guiding) return;
  store.guiding = true;
  // A running Undo all ends first: the plan must start from the state it was heading for, or its first click (which
  // ends the rewind) would undo what the plan counts as done.
  store.stopRewind();
  store.open('tunero');
  if (!store.state.scanned) store.markScanned();
  const plan = autoplayPlan(store.state, store.demo);
  const pages = [...new Set(plan.map((step) => step.page))];

  store.closeSheet();

  if (reducedMotion()) {
    store.appPage = 'overview';
    for (const step of plan) store.apply(step.changes);
    store.guiding = false;
    return;
  }

  let stopped = false;
  const stop = (event: Event) => {
    if (!event.isTrusted) return;
    // Esc only takes over here; let through, it would also close the Tunero window the visitor takes over in. The
    // listeners stay until the current move ends, so a second Esc in that time counts as one for the window again.
    if (event instanceof KeyboardEvent && event.key === 'Escape' && (!stopped || event.repeat)) {
      event.preventDefault();
      event.stopPropagation();
    }
    stopped = true;
  };
  window.addEventListener('pointerdown', stop, true);
  window.addEventListener('keydown', stop, true);
  const cursor = makeCursor(from);
  let hovered = null as Element | null;
  /** Moves to a button and presses it; false when it is not there or the visitor took over. */
  const clickOn = async (selector: string, { dwell, after }: { dwell: number; after: number }, tries?: number) => {
    const target = await find(selector, tries);
    if (!target || stopped) return false;
    await reveal(target);
    await cursor.moveTo(target);
    if (!stopped) await cursor.hover((hovered = target), dwell);
    if (!stopped) await cursor.press(target);
    // The visitor may have taken over during the press: their click, not the guide's, counts then.
    if (stopped) return false;
    target.click();
    await wait(after);
    return !stopped;
  };
  const auto = (target: string) => `[data-auto="${CSS.escape(target)}"]`;
  try {
    await wait(450);
    for (const step of plan) {
      if (stopped) break;
      if (store.guideStep?.page !== step.page) store.guideStep = { page: step.page, index: pages.indexOf(step.page) + 1, total: pages.length };
      if (store.appPage !== step.page) {
        await clickOn(`[data-nav="${step.page}"]`, { dwell: 110, after: pageSettle });
        if (stopped) break;
        store.appPage = step.page;
      }
      if (step.view && store.view !== step.view) {
        await clickOn(auto(`view:${step.view}`), { dwell: 140, after: pageSettle });
        if (stopped) break;
        store.setView(step.view);
      }
      let reached = true;
      for (const [index, target] of step.clicks.entries()) {
        const several = step.clicks.length > 3 && index < step.clicks.length - 1;
        reached = reached && (await clickOn(auto(target), several ? rhythm.tick : rhythm.button));
        if (stopped) break;
      }
      if (stopped) break;
      const first = step === plan[0];
      reached = reached && (await clickOn(auto(sheetGo), first ? rhythm.ask : rhythm.askAgain));
      if (stopped) break;
      if (!reached) {
        // A button was not there: the change is made all the same, so the plan still ends with everything done.
        store.closeSheet();
        store.apply(step.changes);
        continue;
      }
      while (!stopped && (store.sheet?.phase === 'running' || store.removing)) await wait(60);
      if (!stopped && store.sheet) await clickOn(auto(sheetClose), first ? rhythm.result : rhythm.resultAgain);
      else if (!stopped) await wait(rhythm.result.after);
    }
    if (!stopped) {
      store.guideStep = null;
      // Back to where a new user starts. The visitor may take over on the way there: then the page stays theirs.
      if (store.view === 'full' && (await clickOn(auto('view:simple'), rhythm.button))) store.setView('simple');
      if (await clickOn('[data-nav="overview"]', { dwell: 140, after: 0 })) store.appPage = 'overview';
    }
  } finally {
    window.removeEventListener('pointerdown', stop, true);
    window.removeEventListener('keydown', stop, true);
    hovered?.toggleAttribute('data-guide-hover', false);
    cursor.remove();
    store.guideStep = null;
    store.guiding = false;
  }
}
