// fuzzy matching for the command palette: a needle's letters must appear in
// order. a straight substring beats scattered letters, and matches at the
// start of the text or of a word beat matches in the middle.

export type Range = readonly [start: number, end: number];

export interface FuzzyHit {
  score: number;
  /** half-open index ranges of `text` that matched, for highlighting */
  ranges: Range[];
}

const SUBSTRING_SCORE = 100;
const START_BONUS = 40;
const WORD_BONUS = 20;
const LETTER_SCORE = 4;
const RUN_BONUS = 6;
const GAP_COST = 1;
const WORD_BREAK = /[\s\-_/.:]/;

const startsWord = (text: string, index: number): boolean => index === 0 || WORD_BREAK.test(text[index - 1] ?? "");

function substringHit(needle: string, text: string): FuzzyHit | null {
  let at = text.indexOf(needle);
  if (at < 0) return null;
  // a later occurrence at a word start reads better than an earlier one mid-word
  for (let next = at; next >= 0; next = text.indexOf(needle, next + 1)) {
    if (startsWord(text, next)) {
      at = next;
      break;
    }
  }
  const bonus = at === 0 ? START_BONUS : startsWord(text, at) ? WORD_BONUS : 0;
  return { score: SUBSTRING_SCORE + bonus + needle.length * LETTER_SCORE - Math.min(at, WORD_BONUS), ranges: [[at, at + needle.length]] };
}

function scatteredHit(needle: string, text: string): FuzzyHit | null {
  const ranges: [number, number][] = [];
  let score = 0;
  let from = 0;
  // by code point, so an emoji is one letter
  for (const letter of needle) {
    const at = text.indexOf(letter, from);
    if (at < 0) return null;
    const last = ranges.at(-1);
    if (last && last[1] === at) {
      last[1] = at + letter.length;
      score += RUN_BONUS;
    } else {
      ranges.push([at, at + letter.length]);
      score -= Math.min(at - from, RUN_BONUS) * GAP_COST;
    }
    score += LETTER_SCORE + (startsWord(text, at) ? RUN_BONUS : 0);
    from = at + letter.length;
  }
  return { score: Math.max(1, score), ranges };
}

interface Folded {
  /** the text lowercased one code point at a time */
  text: string;
  /** for each code unit of `text`, where the code point it came from starts and ends in the original */
  starts: number[];
  ends: number[];
}

// lowercasing can change a string's length, so matching runs on the folded text
// and every range is carried back to whole code points of the original
function fold(text: string): Folded {
  const folded: Folded = { text: "", starts: [], ends: [] };
  let at = 0;
  for (const point of text) {
    const lower = point.toLowerCase();
    folded.text += lower;
    for (let unit = 0; unit < lower.length; unit++) {
      folded.starts.push(at);
      folded.ends.push(at + point.length);
    }
    at += point.length;
  }
  return folded;
}

function unfold(ranges: readonly Range[], folded: Folded): Range[] {
  return mergeRanges(ranges.map(([start, end]): Range => [folded.starts[start] ?? 0, folded.ends[end - 1] ?? 0]));
}

/** case-insensitive; null when the letters aren't all there in order. an empty needle matches nothing. ranges index `text` as given */
export function fuzzyMatch(needle: string, text: string): FuzzyHit | null {
  const wanted = needle.toLowerCase();
  if (wanted === "") return null;
  const folded = fold(text);
  const hit = substringHit(wanted, folded.text) ?? scatteredHit(wanted, folded.text);
  return hit && { score: hit.score, ranges: unfold(hit.ranges, folded) };
}

/** merges overlapping or touching ranges, in order */
export function mergeRanges(ranges: readonly Range[]): Range[] {
  const sorted = [...ranges].sort((a, b) => a[0] - b[0]);
  const merged: [number, number][] = [];
  for (const [start, end] of sorted) {
    const last = merged.at(-1);
    if (last && start <= last[1]) last[1] = Math.max(last[1], end);
    else merged.push([start, end]);
  }
  return merged;
}

export interface TextPart {
  text: string;
  hit: boolean;
}

/** `text` cut into matched and unmatched runs, ready to become text nodes and marks */
export function splitByRanges(text: string, ranges: readonly Range[]): TextPart[] {
  const parts: TextPart[] = [];
  let at = 0;
  for (const [start, end] of mergeRanges(ranges)) {
    if (start > at) parts.push({ text: text.slice(at, start), hit: false });
    parts.push({ text: text.slice(start, end), hit: true });
    at = end;
  }
  if (at < text.length) parts.push({ text: text.slice(at), hit: false });
  return parts;
}
