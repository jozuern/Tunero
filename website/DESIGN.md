# tunero.dev design

The one firm rule (owner): tunero.dev must not look AI generated or like a generic landing page. It shows real
material instead: counts and catalog facts read from the repository at build time, real screenshots, registry
values. Besides that: nothing untrue (no invented numbers, no performance claims the sources do not carry), no
telemetry, the copy rules (no en or em dashes, middle dots, ellipsis characters, bullets or "(s)"
plurals in visible text; `DocLintTests` checks `website/src`), English and German.

## Goal

Someone who spends 30 seconds on the site should have felt what the app does, remember the site, and trust the app
with full access to their PC. Someone who only wants the download gets it in one click from anywhere.

## Idea: fix this PC

The site is a Windows 11 style desktop running in the browser, and it is a neglected one. The visitor opens Tunero on
it, runs the scan, applies fixes and watches the desktop around the window get cleaner. Then they press Undo all and
watch it rewind. Doing it is the explanation; the rewind is the trust.

## The experience

0. **Boot.** About 2 s, first visit of a session only (remembered in `sessionStorage` with the demo state), skipped by any key or click and when
   the visitor turned animation effects off. Black screen, the Tunero mark, then a few boot lines that are true and read at build
   time: version, the signature, the number of checks and tweaks. Hard cut to the desktop.
1. **The demo PC.** A desktop full of the clutter Tunero removes: toasts (cloud sync nag, "get more out of Windows"
   style suggestions, a feedback request), a crowded tray, recommendations and an account nag in Start, trending
   content in search, a long startup list, a restless wallpaper. A watermark in the corner, styled like the Windows
   test mode watermark: "Demo PC, Windows 11 Pro. Nothing here touches your computer." The demo PC is Pro because
   some of its tweaks are documented for Pro and up. Which tweaks its sets have is decided by the catalog's own
   conditions (`appliesTo`, `recommendWhen`) for the facts of this PC (`scenario.pc` in `src/lib/demo.ts`), as in the app:
   one that Microsoft supports only on Enterprise and Education is not among them. The Tunero icon on the desktop pulses until it is
   opened.
2. **Tunero.** A recreation of the real app in its Fluent look and its words: every label comes from the app's
   `Strings*.resx` (`src/desktop/app/appKeys.ts` lists the keys), everything about a change from the catalog. A key the app
   no longer has stops the build.
   - The rail has the app's places in its order (`places.ts`, compared with `PlaceRegistry.cs` by a test) and at its foot
     the switch between the two views. The demo opens in the simple view, which is what a new user sees; the full view adds
     its places, the exact name and the values of each change, and tables. The session remembers the view.
   - The Overview scans when it opens and says in one sentence what needs you. The demo set: the display at 60 Hz of 144
     (rated 5), the processor turbo blocked by the power plan (4), memory below its rated speed (3) and many startup
     programs. The memory is a step of the visitor's own, in the BIOS, and stays when Tunero is done: the demo does not
     pretend a program can do that. Turbo is fixed by the tweak the catalog names for it, with the rating the catalog gives
     it when turbo is blocked.
   - Windows tweaks shows the app's sets (`tweak-sets.json`) in everyday words (`plain.json`), Fix a problem six of the
     app's symptoms (`symptoms.json`) with the pages of their first checks. Apps removes the preinstalled apps, Startup
     turns programs off, Changes takes everything back.
   - The other places need the files, games and hardware of a real PC. They show the app's own lines on what it has there
     and the explanation pages that fit, never an invented result. At the foot of each played page one line names what else
     the app has at that place.
   - The impact is a word with bars: Small, Noticeable, Large. A rating of 0 shows no mark; the details say "No FPS effect".
3. **Changing.** Every change goes through one window (`ChangeSheet.svelte`, state in `lib/sheet.ts`), as in the app: it
   lists what will change with a tick each, shows the exact values on demand, runs them one after the other and says what
   people will notice, with Undo per row. The details of each change show what it writes (registry key and value from the
   catalog, or the power plan setting with its old and new value) and its sources, the ones its explanation page cites,
   with a link to that page on this site. The desktop reacts at the same moment: the toast stops, the tray icon goes, the
   Start ad goes, the startup list shrinks, removed apps fly out of Start. Every desktop effect is something that change
   really does; one that Windows shows only after the next sign-in says so and changes nothing here. No frame rates, no
   speed numbers.
4. **Undo.** Changes page, Undo all: the desktop rewinds change by change, back to the cluttered state, except the removed
   apps, which stay removed as in the app (only the Microsoft Store brings them back).
5. **The desktop is the navigation.**
   - Taskbar: an Install Tunero button that is always there, and a "Details and FAQ" link to the classic page. The demo
     label next to it ("Nothing here touches your computer") keeps its whole text at every width: where the taskbar is
     full the tray gives way and shows as many of its startup icons as fit (the others go behind the chevron, as in
     Windows), below 1024 px the clock goes, and below 960 px the link keeps only its icon.
   - Install is a plain link to the exe. After a click on any Install, a notification says that the download runs and
     links to the classic page's answer on the SmartScreen warning. On a device that is not a Windows PC (a Mac, a
     tablet) it says instead that the exe needs a Windows 11 PC and offers the link to copy.
   - Start button: a generic grid icon (not the Windows logo). Start holds search and a pinned GitHub tile. Search
     finds what visitors type: Install, winget, Chocolatey and Scoop, Tunero itself (scan, tweaks, undo), the source
     code, the pictures of the real app, the lists of explanations and of what is left out, the questions (Windows versions, uninstall, SmartScreen), the rating board, the bug form, support on Ko-fi,
     Why trust it (virus, free, telemetry), the changelog (update), Settings, Privacy and the legal notice. Each word of
     the query has to start a word of a result ("win 10"); with no result it points to the classic page. When Start is
     taller than the browser window it scrolls, and its foot with the account and power buttons stays in view.
   - Desktop icons: Tunero; a "Why trust it" folder in an Explorer window (code signature, source code, GPL-3.0, no
     telemetry, how undo works, checking the SHA-256, what it leaves out on purpose); Notepad with the changelog;
     Settings with language (EN, DE) and theme (light, dark), which switch the whole desktop; Screenshots, a window like
     the Photos app with four dark pictures of the real app; and a GitHub shortcut
     (a generic code icon with a shortcut arrow) that opens the repository in a new tab. The headline's last line
     links to the source code too. Labels and line icons are dark on the light wallpaper and white on the dark one.
   - Below the icons, in small print: Legal notice and Privacy. The start page has no footer, and the legal notice
     has to be one click away from it.
   - Windows can be moved, minimized, maximized and closed; one open window at a time in the compact layout.

### Set pieces (WebGL)

- **Wallpaper:** a full screen fragment shader (raw WebGL2, no library). Its restlessness follows a single
  `clutter` value from 1 (demo state) to 0 (everything fixed), eased, so fixing calms it and undo stirs it up again.
  Neglect shows as muddy colour, grain, a wobble and faster motion, never as dropped frames or glitches: on a site
  about a faster PC, anything that looks like lag reads as the site being slow.
  Paused when the tab is hidden, rendered once and frozen with animation effects off. Drawn with at most about 720p of
  pixels (1280 x 720, capped at 1.5 device pixel ratio; the browser scales the soft picture up, and full resolution
  dropped frames on laptop graphics), on every refresh up to about 110 Hz and on every second, third or fourth one of
  faster monitors (a whole number of refreshes, so each frame stays on screen equally long: 60 frames a second on
  144 Hz stutter), and with fewer pixels once frames keep coming slowly.
  Until the shader draws, a still of its first frame stands in (`public/wallpaper/`, neglected and fixed in both themes,
  made by `npm run render:wallpaper` after a change to the shader; the browser tests fail while they are out of date), so
  the hand-over cannot be seen. It also stands in without WebGL2.
- **The arrival:** on an untouched demo PC three notifications pile up at once, then come one at a time. The pile
  holds only as many as fit between the "This PC" widget and the taskbar (measured, not guessed: a German one runs to
  more lines), one while a window is open on a screen below 1500 x 960 or the note after Install shows, none where not
  even one fits, and it shrinks when the browser window does. A headline
  sits on the wallpaper like the clock of a lock screen, with "Watch Tunero fix it", "Fix it yourself" and a link to
  the comparison. A "This PC" widget in the corner shows the values the two big fixes change (the refresh rate counts
  up from 60 to 144 Hz, turbo goes from blocked to allowed) and the startup count.
- **Shatter:** what a change removes from the desktop (marked `data-effect` or `data-change`) bursts into specks of its
  own colours that stream into Tunero's Changes entry, with a ripple in the wallpaper where it was
  (`particles.ts`, ripples in the shader). Calm, not fireworks: at most 240 soft round specks per burst and 900 in
  flight, each on a fixed eased path (drift out, wait, arc into the target), leaving in a stream; the ripple bends
  the picture like glass with a thin rim, slows as it grows, is sized by what burst and is gone in 1.8 s.
- **Watch Tunero fix it** (`guide.ts`, plan in `lib/autoplay.ts`): a cursor clicks the real buttons page by page, the
  clicks a visitor would make (Improve on the Overview, the sets the desktop shows something of, the startup table of the
  full view, the ticks of the apps), each through the window that asks. The app has no button that does all of this, and the
  demo does not pretend it has one. Any key or click takes over; changes already confirmed run to their end, as in the app.
  About 45 seconds. The cursor moves like
  a hand (timed by distance), rests on a button in its hover state before it presses it, and the page glides to the next
  one; a caption above the take-over hint names the step ("Step 1 of 4: Improve what the scan found"). Each click is seen
  where it lands: the window ticks its rows off one after the other; a switched row lights up; a removed app folds away
  and unfolds under Removed apps; the icon of Changes pops. These belong to the pages, so a visitor's own clicks get them too.
- **The finale:** when nothing of the clutter is left (tweaks that show nowhere on the desktop do not count) and the last
  result is closed, the wallpaper blooms and a band of light sweeps across, and an end card counts
  what was done and offers Install, the comparison and Undo all.
- **Before/after:** a line the visitor drags across the whole screen; the shader splits the wallpaper, and the
  taskbar, Start and notifications are drawn twice from a view of the store that only shows (`comparisonView`).
- **Sound:** off until the tray speaker turns it on (localStorage `sound`): a chime per notification, a pop per
  shatter, a click per guided click, a chord at the finale. Web Audio, no files.
- **The dive:** opening a change's details zooms through the Tunero window into the place it writes, the registry
  path drawn as a tunnel of key segments (CSS 3D transforms over the shader), then back out.

### Brand and third parties

No Microsoft logos and no real third-party app icons or names on the demo PC: generic names and icons (Fluent UI
System Icons, MIT) such as "Cloud sync" or "Game launcher". The removable inbox apps are the exception for names: they
show the display names from the catalog (`appx.json`), because that list is what the app offers, with generic icons.
The look is Windows 11; the labels are ours.

### Download and the real app on the start page

Under the two demo buttons the headline offers the download itself: `Tunero.exe` with its version and size (from the
latest release), free, signed, for which Windows, and the winget command with a copy button. The Screenshots window opens
from the headline's last line, its desktop icon (from 720 px of height on, where a sixth icon fits) and Start's search;
its taskbar button is there while it is open. It answers whether the product looks like the demo.

Its pictures are `overview`, `tweaks`, `search` and `system-info` (`src/lib/screens.ts`): `src/assets/screens/<name>-<lang>-dark.png`
where there is one, 2600 x 1880 like the classic page's, else the English one there, else the README's in
`docs/screenshots/`. Putting a file there is all it takes to use it. Dark in every language.

## Classic page

`/classic/` (and `/de/classic/`): a calm, scrollable, static page that works without JavaScript. Download and package
manager commands, the trust facts, the rating board (every check and tweak with its gaming rating), FAQ, privacy and
legal links. It is the target of the taskbar's link, the `<noscript>` content, and the first link in the page for
screen readers and keyboard users. Visitors see it named "Details and FAQ", because "classic" read as an old version
of the site; the address and the code keep "classic".

Under the jump links stands a screenshot of the real app, the Overview after a scan, dark in both languages
(`src/assets/screens/`, rendered in the test VM with `--screenshot --shot-scale 2`, so 2600 x 1880 pixels for the 1300 x 940 window; Astro writes AVIF and WebP in five widths at quality 90). The page shows the window about 850 px wide; the double
resolution keeps its text sharp on high-density screens, phones above all. It is all a phone sees of Tunero, as phones get no demo PC. The caption says it is the test VM, since the picture names
Hyper-V's graphics, and links the full size image for zooming. Render it again when the Overview changes visibly.

On a phone it runs to more than fifteen screens, so jump links under the lead lead to Download, Why trust it, Ratings
and Questions, and the header (the way back to the demo, the language switch) stays at the top while it scrolls. The
language switch keeps the part the visitor is in, also a question, whose anchor has the other language's word
(#remove, #entfernen). Each name on the rating board links to its explanation page, which ends with its
sources: the board's claims can be checked one by one. The questions also answer which Windows versions it runs on
and where to report a problem. On a device that is not a Windows PC, the download says that Tunero.exe needs a
Windows 11 PC and offers to send the link there (the share sheet, or the clipboard), and the note after a click on the
download leaves out the SmartScreen warning.

## Explanation pages

Every explanation page of the app has an address in both languages, built from the app's own files: `/tweaks/<id>/` for
tweaks and repairs, `/checks/<id>/` for the scan's checks (the ids of `Catalog/Docs`), and `/left-out/<id>/` for each
tweak Tunero leaves out (the ids of `notincluded.json`, the reasons of `docs/not-included.md`). They are for someone who
searched for one setting and has never heard of Tunero, so each stands alone: what it is, the facts at a glance, what
changes (registry key, value, Windows default), undo, then the app's sections in the app's order, sources, related pages,
and at the end one card on what Tunero is with the download. Addresses do not change: the app and other sites link to them.

- They look like a document, not like a product page: the classic page's frame, one column, no pictures, no icons.
- They read without a script. Only the lists have one, for the search, which loads one JSON list from this site when the
  visitor turns to the field; without a script the field is not there and the list below has everything.
- The app shows a check's page for one PC and one result. The site has no PC: the page shows the result the check is there
  for (`outcomes` in `src/lib/page-text.ts`), lists the other results under it with what differs, marks steps that only
  some PCs get ("Only where it applies"), and shows a framed name where the app fills in a value of the PC
  (`src/i18n/page-values.ts`).
- Above that result a small line says that it is what the scan reports, so nobody reads it as a statement about their own
  PC. The page's description, its row in the list and its hit in the search say instead what the check looks at and why
  that matters (`src/i18n/check-about.ts`, one text per check and language; a test names a check without one).
- What a check says when it could not run never comes first. A summary text stands under the status its `::: status` block
  names first. Where another result than the first one is what people search for, `leading` in `src/lib/explain.ts` says so.
- The pages speak to readers in the app too, so they name the place ("the list in Tunero", "the Startup page in Tunero")
  instead of pointing at something above; `explain.test.ts` has the words. A check with a Fix button has a way by hand.
- The rating is the rating board's; a 0 is said in words. The time a fix takes is named as our estimate. The page of a
  repair (`fix.*`) has the rating of the check it repairs, but never more than the repair's own.
- Tweaks the app builds on the PC are not in the catalog: their risk, restart and the rest come from
  `src/lib/built-tweaks.json`, which a test of the app writes and compares with the code (`BuiltTweakFactsTests`).
- A German page never waits for a translation: a left-out tweak without a German text in `src/i18n/left-out-de.ts` shows
  the app's short German reason and the English text, marked as English. When the English reason changes, a test names it.
- Something new in the app's files that the site cannot show (a kind of action, a block, Markdown it does not know) stops
  the build or a test, with the place to extend.

`/undo-test/` says what happened when everything was undone on the test PC: the numbers come from the row of
`docs/vm-test-plan.md` (`src/lib/undo-test.ts`), with date, build and version, what is not in them and what the test does
not show. After a new run, change the row; the build stops when it reads differently, so the page's text is checked too.

## Phones and small screens

Phones do not get the demo PC (owner, 2026-10-21): the home page sends them to the classic page before anything
paints, in the same language and with the hash, and the classic page hides its demo link there. A phone is narrower
than 900 px, or a touch screen under 500 px tall (held sideways); the query lives in `src/lib/phone.ts`.

A short browser window (a laptop screen less the browser's bars, a zoomed page, down to about 400 px tall) keeps
every part of the desktop clear of the others: the headline is centred in the band between the "Start here" tip and
the small print above the taskbar, with its size following the height too; below 760 px the winget command goes, below
640 px its counts and the facts of the download, below 520 px
its paragraph (the taskbar's demo label still says nothing here touches the visitor's computer), and the legal links
move beside the icons; below 460 px the icons get smaller. The end card stays above the taskbar and scrolls inside
where it must.

A desktop browser made narrower than 900 px after the page loaded keeps the demo in its compact layout: Tunero fills
the screen, a strip above it counts the demo PC's nags, startup programs and apps, and the other windows open as
sheets. Install downloads there as everywhere on a Windows PC; on anything else (a tablet turned upright, a Mac) it
copies the link to open on a PC.

## Language

English at `/`, German at `/de/`. An English page sends a visitor on to its German version when their browser asks for
German before English (`navigator.languages`), before anything paints (`Base.astro`). A click on a language switch
(`data-lang-choice`: the classic page's, the demo's Settings) is kept in localStorage (`lang`) and wins from then on; any
other link to a German page chooses nothing. A question's anchor changes to the German one on the way. Never the other
way: a German address was asked for by name, and search engines, which read in English, have to reach it.

## Accessibility and motion

- Motion: the demo animates whatever the system's reduced motion setting says (owner, 2026-10-21: the show is the
  point). Settings > Accessibility > Animation effects turns it off (localStorage `motion`): no boot, a still
  wallpaper, no shatter, the guided fix applies at once, instant window and rewind transitions.
- Every window, icon and control is reachable by keyboard; Esc closes the active window; focus moves into a window
  when it opens and back when it closes: to what opened it, else to the window in front, else to its taskbar button, never
  to the page. Windows are `role="dialog"` with their title as label.
- Text contrast meets WCAG AA in both themes; the shader never sits behind body text without a solid surface.

## Tech

- `website/`, Astro 7 (static output, `/` English, `/de/` German) with one Svelte 5 island for the desktop. Svelte transitions and the Web Animations API for motion; no GSAP and no other animation
  library.
- `src/lib/repo.ts`, `board.ts`, `release.ts`: facts from the repository at build time (counts, check titles and
  ratings, tweak ratings, registry values, changelog, the app's strings; the latest release, asked once per build).
- `src/lib/page-text.ts`, `explain.ts`, `changes.ts`, `left-out.ts`, `undo-test.ts`: the explanation pages and the undo
  test (above); `find.ts` and `find-list.ts` their search; `src/i18n/explain.ts` the words around them.
- `src/lib/demo.ts`: the demo scenario, a list of check and tweak ids, each with the desktop effect it drives. Titles,
  everyday texts, ratings, summaries and values are read from the catalog; the build fails when an id no longer exists.
- `src/desktop/app/`: the Tunero window. `places.ts` holds its places and their sections, `appKeys.ts` the app's strings
  it uses; the build fails when the app no longer has one of them.
- `src/lib/demo-state.ts`, `src/lib/sheet.ts` and `src/lib/windows.ts`: what the demo state does, the window that asks
  before a change, and where the windows go, without the DOM and tested with node; `src/desktop/store.svelte.ts` holds them in Svelte runes, and `src/desktop/effects.ts` shows
  each change on the desktop (shatter, trail).
- `src/i18n/en.ts`, `de.ts`: the copy of the classic page and the pages around it; `desktop-en.ts`, `desktop-de.ts`:
  the demo desktop's copy.
- Fonts: Segoe UI Variable and Cascadia Mono where Windows has them, `system-ui` and `ui-monospace` elsewhere. No web
  fonts.
- Budget: at most 150 KB of JavaScript (gzip) for the desktop island, first paint of the desktop under 1.5 s on a
  mid range laptop; the build fails above the budget (`astro.config.mjs`). `astro.config.mjs` adds `modulepreload` links
  for the island's scripts, so they load with the page instead of after it, and the page asks for the wallpaper's still
  with the page.
- Checks: `npm run build` runs `astro check` (the .astro and .ts files), `svelte-check` with warnings as errors (the
  .svelte files) and the build; `npm test` the node tests in `src` (also the
  typography rule, since a push that changes only the site does not wait for the app's tests); `npm run test:e2e` the browser tests in `e2e/`
  against the built site (Playwright with Chromium: `npx playwright install chromium` once, or `CHROMIUM_PATH` for a
  Chromium already there). They stop at once when `dist/` is older than the site's sources or the app files it reads
  (`e2e/fresh-build.ts`), so a stale build cannot pass locally while CI fails. The browser tests hold what broke once and was fixed by hand: windows in reach on a small
  screen, the focus on open, minimize and Esc, the session after a reload and a language switch, the boot once per
  visit, a session from an older deploy, no flash of the untouched PC, the visitor taking over the guided fix, a
  notification that comes back visible, a comparison that changes nothing, the wallpaper's stills and pixel cap, the
  demo label's whole text at every width, the links to the repository and the legal pages, the note after Install, and
  the language following the browser. `change.spec.ts` holds the way through the window that asks: ticks, values, result
  and undo, in both views. `visitors.spec.ts` holds what visitors once could not do: short laptop windows
  where the headline ran under the taskbar and notifications covered the widget, Start's search for
  winget, uninstall or a bug report, a tweak's sources, Install on a Mac, and the long classic page on a phone.
  `accessibility.spec.ts` runs axe-core's WCAG 2 A and AA rules (`@axe-core/playwright`) on every kind of page in light
  and dark: the desktop, each window and Tunero page, the compact layout, the classic page, the explanation pages and their lists, the legal
  and 404 pages. `explanations.spec.ts` follows every link inside the built site and tries the search. axe cannot
  judge the contrast of text over the wallpaper, so that stays a check by eye.
- Deploy: `pages.yml` tests and builds `website/`, runs the browser tests and publishes it to tunero.dev;
  `website-check.yml` runs the same on pull requests.

## Testing

- The build fails on a missing demo id, a count that disagrees with the README, or a missing translation key.
- Checked in Chrome at 1920 x 1080, 1366 x 768 and 390 x 844, light and dark, English and German, with reduced
  motion, keyboard only, and with WebGL turned off. Lighthouse performance and accessibility on both pages.
