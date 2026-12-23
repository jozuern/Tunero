import en, { type Strings } from './en.ts';
import de from './de.ts';

export type Lang = 'en' | 'de';
export type { Strings };

export const t = (lang: Lang): Strings => (lang === 'de' ? de : en);

/** The address of a page in a language: `path` is the English one ("/", "/classic/"). */
export const localPath = (lang: Lang, path: string) => (lang === 'de' ? `/de${path}` : path);

/**
 * The questions' anchors as [English, German] pairs (#remove, #entfernen): both lists hold the same questions in the same
 * order. The language switch and the redirect to German keep the visitor's place by mapping one to the other.
 */
export const questionAnchors = en.faq.items.map((item, index) => [item.id, de.faq.items[index].id]);
