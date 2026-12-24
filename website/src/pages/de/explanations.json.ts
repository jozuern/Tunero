// What the search on the lists of explanations loads when someone starts to type (components/explain/Search.astro).
import type { APIRoute } from 'astro';
import { findList } from '../../lib/find-list.ts';

export const GET: APIRoute = () => Response.json(findList('de'));
