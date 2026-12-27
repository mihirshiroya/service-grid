import type { Entry, Ticket } from './api/models';
import { nearest } from './similarity';

const included = new Set([
  'Reply',
  'Connected',
  'Missed',
  'Resolve',
  'Resume',
  'Reopen',
  'Cancel',
  'Close',
  'Completed',
  'Resolution proposed',
  'Follow-up needed',
  'No access',
]);

// Timeline is newest first. Keep the latest eligible update and rank older
// excerpts by issue similarity. Never synthesize text or quote private notes.
export function handover(ticket: Pick<Ticket, 'tenantId' | 'id' | 'issue'>, entries: Entry[]) {
  const seen = new Set<string>();
  const eligible = entries.slice(0, 30).filter((e) => {
    if (e.ticketId !== ticket.id || e.tenantId !== ticket.tenantId || !included.has(e.kind))
      return false;
    const key = e.body.trim().toLowerCase();
    if (!key || seen.has(key)) return false;
    seen.add(key);
    return true;
  });
  const [latest, ...older] = eligible;
  if (!latest) return [];
  return [
    latest,
    ...nearest(ticket.issue, older, (e) => e.body)
      .slice(0, 2)
      .map((m) => m.row),
  ].map((entry) => ({
    entry,
    excerpt: entry.body.length > 220 ? entry.body.slice(0, 220) + '…' : entry.body,
  }));
}
