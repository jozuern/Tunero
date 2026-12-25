// The Markdown of the app's explanation pages as HTML for the site: the small part of Markdown those pages use
// (paragraphs, lists, bold, code, links, source numbers), the ":::" blocks the app fills in per result, and the
// {{placeholders}} it fills with a value of the PC. The app shows a page for one PC (Optimizer.Core/Docs/DocStore.cs);
// the site has no PC, so it shows the general text, marks what only some PCs get, and leaves a named gap for a value.
import { read } from './repo.ts';
import { valueName } from '../i18n/page-values.ts';
import type { Lang } from '../i18n/index.ts';

/** A line of a page, or a ":::" block around lines. */
export type Node = string | { kind: string; arg: string; children: Node[] };

/** Which result a page is read for. */
export interface Case {
  status: string;
  variant: string;
}

export interface Section {
  heading: string;
  nodes: Node[];
}

export interface PageText {
  title: string;
  /** Titles of single results, between the title and the first section. */
  otherTitles: Node[];
  sections: Section[];
  /** The variants its summary names: they are results of their own. Any other variant is a detail of some PCs. */
  variants: Set<string>;
  /** The conditions the page also has a text without ("::: ifnot x"): that text is the general one. */
  answered: Set<string>;
}

/** Marks a line that only some PCs get; removed again when the line becomes HTML. */
const some = '\u0001';

const docsDir = (lang: Lang) => `src/Optimizer.Core/Catalog/Docs/${lang}`;

/**
 * Text several pages share ("::: include recoveryKey 3 4"), with the page's own source numbers, as DocStore does it.
 * A word at the end ("::: include menuPath SecureBoot") takes the place of $name in it.
 */
const include = (text: string, lang: Lang) =>
  text.replace(/^::: include (\w+)((?: \d+)*)(?: ([A-Za-z]\w*))?[ \t]*$/gm, (_, name: string, list: string, word?: string) => {
    const numbers = list.trim().split(' ');
    const shared = read(`${docsDir(lang)}/shared.${name}.md`).trim().replace(/\[\$(\d)\]/g, (_mark, at: string) => `[${numbers[Number(at) - 1]}]`);
    return word ? shared.replaceAll('$name', word) : shared;
  });

export function parseNodes(text: string): Node[] {
  const root: Node[] = [];
  const open: Node[][] = [root];
  for (const line of text.split('\n')) {
    const block = line.trim().match(/^:::\s*(\w*)\s*(.*)$/);
    if (!block) open.at(-1)!.push(line);
    else if (!block[1]) {
      if (open.length === 1) throw new Error(`A ":::" closes nothing in: ${text.slice(0, 80)}`);
      open.pop();
    } else {
      const children: Node[] = [];
      open.at(-1)!.push({ kind: block[1], arg: block[2].trim(), children });
      open.push(children);
    }
  }
  if (open.length > 1) throw new Error(`A ":::" block is not closed in: ${text.slice(0, 80)}`);
  return root;
}

const names = (nodes: Node[], kind: string): string[] =>
  nodes.flatMap((n) => (typeof n === 'string' ? [] : [...(n.kind === kind ? n.arg.split(',').map((x) => x.trim()) : []), ...names(n.children, kind)]));

export function parsePage(markdown: string, lang: Lang): PageText {
  const text = include(markdown, lang);
  const title = text.match(/^# (.+)$/m)?.[1].trim();
  if (!title) throw new Error('An explanation page without a title');
  const [head, ...parts] = text.split(/^## /m);
  const sections = parts.map((part) => ({ heading: part.slice(0, part.indexOf('\n')).trim(), nodes: parseNodes(part.slice(part.indexOf('\n') + 1).trim()) }));
  return {
    title: title.replace(/\s*\{\{\w+\}\}/g, ''),
    otherTitles: parseNodes(head.slice(head.indexOf('\n') + 1).trim()),
    sections,
    variants: new Set(names(sections[0].nodes, 'variant')),
    answered: new Set(sections.flatMap((s) => names(s.nodes, 'ifnot'))),
  };
}

/** Whether a block shows for this result: yes, no, or on some PCs only. */
function shows(block: Exclude<Node, string>, page: PageText, result: Case): boolean | 'some' {
  const args = block.arg.split(',').map((x) => x.trim());
  switch (block.kind) {
    case 'status':
      return args.includes(result.status);
    case 'variant':
      return args.includes(result.variant) || (args.some((x) => x === 'default' || page.variants.has(x)) ? false : 'some');
    // The app's text for games, as in its reports and its search, where it does not know the usage profile either.
    case 'goal':
      return args.includes('gaming');
    case 'ifnot':
      return true;
    case 'if':
      // The Fix button is on the row of the app this page belongs to: the site says so on its own (checks page).
      if (block.arg === 'fix') return false;
      // The app cannot say whether a PC it does not see is encrypted: it warns, as DocStore does for an unknown state.
      if (block.arg === 'encryptionUnknown') return true;
      if (block.arg === 'encrypted') return false;
      if (block.arg === 'laptop') return 'some';
      return page.answered.has(block.arg) ? false : 'some';
    default:
      throw new Error(`A ":::" block the site does not know: ${block.kind}`);
  }
}

/** The Markdown lines for one result. A blank line at every edge of a block keeps its text a paragraph of its own. */
export function linesFor(nodes: Node[], page: PageText, result: Case, mark = ''): string[] {
  return nodes.flatMap((node) => {
    if (typeof node === 'string') return [node.trim() ? mark + node : ''];
    const show = shows(node, page, result);
    return show ? ['', ...linesFor(node.children, page, result, show === 'some' ? some : mark), ''] : [''];
  });
}

/** One thing a check can say, in the words of its summary, and the results it says that for. */
export interface Outcome {
  status: string;
  /** Markdown. */
  summary: string;
  cases: Case[];
}

/**
 * What a check can say, worst first: every text of its summary, once. `noSteps` names the results that ask nothing of
 * the reader, which come after those that do; `leading` the variant to begin with, where the first one is a special case.
 * A text for several statuses stands under the one it names first, which it is written for: "::: status Unknown,Problem"
 * is what a check that could not run says, and nobody would look for it under Problem. A text that counts for such a
 * check never comes first.
 */
export function outcomes(page: PageText, noSteps: (result: Case) => boolean = () => false, leading?: string): Outcome[] {
  type Found = Case & { statuses: string[] };
  const found: Found[] = [];
  const walk = (nodes: Node[], statuses: string[] | undefined, variant: string | undefined) => {
    for (const node of nodes) {
      if (typeof node === 'string') {
        // Without a status: a check that could not run has no variant, so "::: variant default" is its text.
        const own = statuses ?? [variant === 'default' ? 'Unknown' : 'Info'];
        const name = variant ?? 'default';
        if (node.trim()) for (const status of own) if (!found.some((x) => x.status === status && x.variant === name)) found.push({ status, variant: name, statuses: own });
      } else if (node.kind === 'status') walk(node.children, node.arg.split(',').map((x) => x.trim()), variant);
      else if (node.kind === 'variant') for (const name of node.arg.split(',')) walk(node.children, statuses, name.trim());
      else walk(node.children, statuses, variant);
    }
  };
  walk(page.sections[0].nodes, undefined, undefined);
  const texts = new Map<string, Found[]>();
  for (const result of found) {
    const summary = linesFor(page.sections[0].nodes, page, result).join('\n').replaceAll(some, '').replace(/\n{2,}/g, '\n\n').trim();
    if (summary) texts.set(summary, [...(texts.get(summary) ?? []), result]);
  }
  const shown = ['Problem', 'Info', 'Ok', 'Unknown', 'Unsupported'];
  return [...texts]
    .map(([summary, results]) => {
      const status = shown.find((x) => results.some((r) => r.statuses[0] === x))!;
      const cases: Case[] = results
        .filter((r) => r.status === status)
        .map((r) => ({ status: r.status, variant: r.variant }))
        .sort((a, b) => Number(b.variant === 'default') - Number(a.variant === 'default'));
      const first = cases[0];
      const open = (status === 'Problem' || status === 'Info') && !noSteps(first) && !results.some((r) => r.status === 'Unknown');
      const rank = first.variant === leading ? -1 : (open ? 0 : 10) + shown.indexOf(status) * 2 + (first.variant === 'default' ? 0 : 1);
      return { rank, outcome: { status, summary, cases } };
    })
    .sort((a, b) => a.rank - b.rank)
    .map((x) => x.outcome);
}

const escape = (text: string) => text.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;');
/** A place to break a long registry path or file name after each backslash, so it wraps at a key and not inside a name. */
export const breakable = (code: string) => escape(code).replace(/\\/g, '\\<wbr>');

/** A gap for a value of the PC. */
const gap = (name: string, lang: Lang) => `<span class="gap">${escape(valueName(name, lang))}</span>`;

/** Bold, code, links, addresses, source numbers and gaps of one line. `sources`: how many the page lists. */
export function inline(text: string, lang: Lang, sources = 0): string {
  let html = '';
  let rest = text;
  while (rest) {
    // An address can hold brackets, as many of Microsoft's do, also at its end: cc976120(v=technet.10).
    const m = rest.match(
      /`([^`]+)`|\*\*([\s\S]+?)\*\*|\[([^\]]+)\]\(((?:[^()\s]|\([^()\s]*\))+)\)|\[(\d+)\]|\{\{(\w+)\}\}|https?:\/\/(?:[^\s<>"()]|\([^\s<>"()]*\))*(?:[^\s<>"().,;:]|\([^\s<>"()]*\))/,
    );
    if (!m) return html + escape(rest);
    html += escape(rest.slice(0, m.index));
    const [whole, code, bold, label, href, source, value] = m;
    if (code !== undefined)
      html += `<code>${code.split(/(\{\{\w+\}\})/).map((part) => (/^\{\{/.test(part) ? gap(part.slice(2, -2), lang) : breakable(part))).join('')}</code>`;
    else if (bold !== undefined) html += `<strong>${inline(bold, lang, sources)}</strong>`;
    else if (label !== undefined) {
      if (!/^https:\/\//.test(href)) throw new Error(`A link the site cannot show: ${href}`);
      html += `<a href="${escape(href)}">${inline(label, lang)}</a>`;
    } else if (source !== undefined) {
      if (Number(source) > sources) throw new Error(`[${source}] has no source`);
      html += `<a class="cite" href="#source-${source}">[${source}]</a>`;
    } else if (value !== undefined) html += gap(value, lang);
    else html += `<a href="${escape(whole)}">${escape(whole)}</a>`;
    rest = rest.slice(m.index! + whole.length);
  }
  return html;
}

/** One line of text without marks, for a description or a search result: a value of the PC as its name in brackets. */
export const plain = (text: string, lang: Lang) =>
  text
    .replaceAll(some, '')
    .replace(/\{\{(\w+)\}\}/g, (_, name: string) => `[${valueName(name, lang)}]`)
    .replace(/\s*\[\d+\]/g, '')
    .replace(/\[([^\]]+)\]\((?:[^()\s]|\([^()\s]*\))+\)/g, '$1')
    .replace(/\*\*|`/g, '')
    .replace(/\s+/g, ' ')
    .trim();

/**
 * Markdown lines as HTML, one string per paragraph or list. Fails on Markdown the pages did not use so far (tables,
 * quotes, headings, pictures), so a new kind of text stops the build instead of showing its marks.
 */
export function blocks(lines: string[], lang: Lang, options: { sources?: number; onlySome?: string } = {}): string[] {
  type Item = { some: boolean; parts: string[] };
  type List = { ordered: boolean; start: number; items: Item[] };
  const out: string[] = [];
  let list: List | undefined;
  let paragraph: { some: boolean; text: string[]; item: boolean } | undefined;
  const note = (isSome: boolean) => (isSome && options.onlySome ? `<span class="only">${escape(options.onlySome)}</span> ` : '');

  const endParagraph = () => {
    if (!paragraph) return;
    const html = inline(paragraph.text.join(' '), lang, options.sources);
    if (paragraph.item) {
      const item = list!.items.at(-1)!;
      item.parts.push(item.parts.length === 0 ? note(item.some) + html : `<p>${paragraph.some && !item.some ? note(true) : ''}${html}</p>`);
    } else out.push(`<p${paragraph.some ? ' class="some"' : ''}>${note(paragraph.some)}${html}</p>`);
    paragraph = undefined;
  };
  const endList = () => {
    endParagraph();
    if (!list) return;
    const items = list.items.map((item) => `<li${item.some ? ' class="some"' : ''}>${item.parts.join('')}</li>`).join('');
    out.push(list.ordered ? `<ol${list.start === 1 ? '' : ` start="${list.start}"`}>${items}</ol>` : `<ul>${items}</ul>`);
    list = undefined;
  };

  for (const raw of lines) {
    const isSome = raw.startsWith(some);
    const line = isSome ? raw.slice(1) : raw;
    if (!line.trim()) {
      endParagraph();
      continue;
    }
    const item = line.match(/^(?:(\d+)\.|-) +(.+)$/);
    if (item) {
      endParagraph();
      const ordered = item[1] !== undefined;
      if (list && list.ordered !== ordered) endList();
      list ??= { ordered, start: Number(item[1] ?? 1), items: [] };
      list.items.push({ some: isSome, parts: [] });
      paragraph = { some: isSome, text: [item[2]], item: true };
      continue;
    }
    if (/^(\||#|>|```|!\[|\* )/.test(line)) throw new Error(`Markdown the site cannot show: ${line.slice(0, 60)}`);
    if (paragraph) {
      paragraph.text.push(line.trim());
      continue;
    }
    // Indented text after a list item belongs to that item; any other text ends the list.
    if (list && /^\s{2,}/.test(line)) paragraph = { some: isSome, text: [line.trim()], item: true };
    else {
      endList();
      paragraph = { some: isSome, text: [line.trim()], item: false };
    }
  }
  endList();
  return out;
}
