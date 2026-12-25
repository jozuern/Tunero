import { test } from 'node:test';
import assert from 'node:assert/strict';
import { blocks, inline, linesFor, outcomes, parsePage, plain } from './page-text.ts';
import { hasValueName } from '../i18n/page-values.ts';
import { pageIds } from './explain.ts';
import { read } from './repo.ts';

const html = (text: string, sources = 3) => blocks(text.split('\n'), 'en', { sources, onlySome: 'Only where it applies:' }).join('');

test('the Markdown of the pages becomes HTML, with everything else escaped', () => {
  assert.equal(html('One <b>line</b>\nand the next.\n\nA `HKLM\\A\\B` and **bold**.'), '<p>One &lt;b&gt;line&lt;/b&gt; and the next.</p><p>A <code>HKLM\\<wbr>A\\<wbr>B</code> and <strong>bold</strong>.</p>');
  assert.equal(html('1. First\n1. Second\n   goes on\n\n   Its own paragraph\n\nAfter'), '<ol><li>First</li><li>Second goes on<p>Its own paragraph</p></li></ol><p>After</p>');
  assert.equal(html('- a\n- b\n3. c'), '<ul><li>a</li><li>b</li></ul><ol start="3"><li>c</li></ol>');
});

test('source numbers lead to their source, and one without a source stops the build', () => {
  assert.equal(inline('x [2].', 'en', 2), 'x <a class="cite" href="#source-2">[2]</a>.');
  assert.throws(() => inline('x [3].', 'en', 2), /no source/);
});

test('links: an address in the text, one with brackets, and nothing but https', () => {
  assert.equal(inline('See https://a.example/x.', 'en'), 'See <a href="https://a.example/x">https://a.example/x</a>.');
  assert.equal(inline('[P](https://a.example/c(v=technet.10))', 'en'), '<a href="https://a.example/c(v=technet.10)">P</a>');
  assert.throws(() => inline('[P](javascript:alert(1))', 'en'), /cannot show/);
  // Five of Microsoft's older addresses under Sources led to a 404 without their last bracket.
  assert.equal(inline('https://a.example/c(v=technet.10)', 'en'), '<a href="https://a.example/c(v=technet.10)">https://a.example/c(v=technet.10)</a>');
  assert.equal(inline('(see https://a.example/c(v=x), https://a.example/d).', 'en'), '(see <a href="https://a.example/c(v=x)">https://a.example/c(v=x)</a>, <a href="https://a.example/d">https://a.example/d</a>).');
});

test('Markdown the pages do not use stops the build instead of showing its marks', () => {
  for (const text of ['| a | b |', '> quote', '### deeper', '```']) assert.throws(() => html(text), /cannot show/, text);
});

test('a value of the PC becomes a named gap', () => {
  assert.equal(inline('runs at {{configured}} MT/s', 'en'), 'runs at <span class="gap">current speed</span> MT/s');
  assert.equal(plain('**{{board}}** with `code` [1]', 'de'), '[Mainboard-Modell] with code');
});

test('every value of every page has a name', () => {
  const names = new Set(['shared.recoveryKey', ...pageIds].flatMap((id) => (['en', 'de'] as const).flatMap((lang) => [...read(`src/Optimizer.Core/Catalog/Docs/${lang}/${id}.md`).matchAll(/\{\{(\w+)\}\}/g)].map((m) => m[1]))));
  assert.ok(names.size > 50);
  assert.deepEqual([...names].filter((name) => !hasValueName(name)), [], 'add them to src/i18n/page-values.ts');
});

const sample = `# A check

## Summary
::: status Problem
Bad.
:::
::: status Problem
::: variant worse
Worse.
:::
:::
::: status Ok
Good.
:::
::: status Unknown,Info
Not read.
:::

## How to fix
Do this.
::: if amd
On AMD, that.
:::
::: if two
Both.
:::
::: ifnot two
The one.
:::
::: variant worse
Hurry.
:::
::: variant detail
A detail.
:::

## Sources
1. https://a.example/
`;

test('a page is read per result: its own text, the general one, and what only some PCs get marked', () => {
  const page = parsePage(sample, 'en');
  const found = outcomes(page);
  assert.deepEqual(found.map((x) => [x.status, x.cases[0].variant, x.summary]), [
    ['Problem', 'default', 'Bad.'],
    ['Problem', 'worse', 'Bad.\n\nWorse.'],
    ['Ok', 'default', 'Good.'],
    ['Unknown', 'default', 'Not read.'],
  ]);
  const fix = (i: number) => blocks(linesFor(page.sections[1].nodes, page, found[i].cases[0]), 'en', { onlySome: 'Some:' });
  assert.deepEqual(fix(0), ['<p>Do this.</p>', '<p class="some"><span class="only">Some:</span> On AMD, that.</p>', '<p>The one.</p>', '<p class="some"><span class="only">Some:</span> A detail.</p>']);
  assert.ok(fix(1).includes('<p>Hurry.</p>'));
});

test('a text that names Unknown first is the one for a check that could not run, whatever else it counts for', () => {
  const page = parsePage(sample.replace('::: status Problem\nBad.\n:::', '::: status Unknown,Problem,Unsupported\nNo log.\n:::').replace('::: status Unknown,Info\nNot read.\n:::\n', ''), 'en');
  const found = outcomes(page);
  assert.notEqual(found[0].summary, 'No log.');
  assert.equal(found.find((x) => x.summary === 'No log.')?.status, 'Unknown');
  // Written for another result, it stays that one's: a drive that is gone is still worth a look. It only never leads.
  const both = parsePage('# A\n\n## Summary\n::: variant defect\n::: status Info,Ok,Unknown\nGone.\n:::\n:::\n::: variant late\nLate.\n:::\n\n## Sources\n1. https://a.example/\n', 'en');
  assert.deepEqual(outcomes(both).map((x) => [x.status, x.summary]), [['Info', 'Late.'], ['Info', 'Gone.']]);
  // The text of "::: variant default" without a status is what a check without a result shows.
  const plain = parsePage('# A\n\n## Summary\n::: variant off\nOff.\n:::\n::: variant default\nNot read.\n:::\n\n## Sources\n1. https://a.example/\n', 'en');
  assert.deepEqual(outcomes(plain).map((x) => [x.status, x.cases[0].variant]), [['Info', 'off'], ['Unknown', 'default']]);
});

test('a result that asks nothing of the reader does not lead its page', () => {
  const page = parsePage(sample.replace('::: status Ok\nGood.\n:::\n', ''), 'en');
  assert.equal(outcomes(page, (x) => x.variant === 'default')[0].summary, 'Bad.\n\nWorse.');
});

test('a block without an end, or an end without a block, stops the build', () => {
  assert.throws(() => parsePage(sample.replace('::: if amd', ''), 'en'), /closes nothing/);
  assert.throws(() => parsePage(sample.replace('Hurry.\n:::', 'Hurry.'), 'en'), /not closed/);
});
