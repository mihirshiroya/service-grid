// Sparse TF-IDF vectors fitted only to this request's authorized examples.
// Cosine scores rank evidence. They are not calibrated probabilities.
const tokens = (text: string) =>
  text
    .normalize('NFKC')
    .toLowerCase()
    .match(/[\p{L}\p{M}\p{N}]+/gu) ?? [];
export function nearest<T>(query: string, rows: readonly T[], text: (row: T) => string) {
  const documents = rows.map((row) => tokens(text(row)));
  const counts = new Map<string, number>();
  for (const doc of documents) {
    for (const term of new Set(doc)) counts.set(term, (counts.get(term) ?? 0) + 1);
  }
  function vector(words: string[]) {
    const v = new Map<string, number>();
    for (const term of words) v.set(term, (v.get(term) ?? 0) + 1);
    let norm = 0;
    for (const [term, count] of v) {
      const weight =
        (1 + Math.log(count)) * (1 + Math.log((1 + rows.length) / (1 + (counts.get(term) ?? 0))));
      norm += weight * weight;
      v.set(term, weight);
    }
    for (const [term, value] of v) v.set(term, value / Math.sqrt(norm));
    return v;
  }
  const target = vector(tokens(query));
  return rows
    .map((row, i) => {
      let score = 0,
        common = 0;
      for (const [word, value] of vector(documents[i])) {
        if (target.has(word)) {
          score += value * target.get(word)!;
          common++;
        }
      }
      return { row, score, common };
    })
    .sort((a, b) => b.score - a.score);
}
export function intakeMatches<T extends { issue: string; state: string }>(
  issue: string,
  rows: T[],
) {
  if (!issue.trim()) return [];
  return nearest(
    issue,
    rows.filter((t) => t.state !== 'Canceled'),
    (t) => t.issue,
  )
    .filter((m) => m.score >= 0.4 && (m.common >= 2 || m.score > 0.99))
    .slice(0, 3);
}
