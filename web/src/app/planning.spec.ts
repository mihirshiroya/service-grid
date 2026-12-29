import { DispatchBoard, Assignment } from './api/models';
import { plan } from './planning';

function visit(id: string, start: string, end: string): Assignment {
  return {
    ticketId: id,
    ticketVersion: 1,
    reference: 'SG-' + id,
    skills: 'Cooling',
    issue: 'Leak',
    duration: '60',
    visit: {
      id,
      startsAt: start,
      endsAt: end,
      area: 'North',
      technicianId: 't',
      ticketId: id,
      tenantId: 'org',
      address: '',
      bufferMinutes: 30,
      status: 'Booked',
      version: 1,
      reassignReason: null,
    },
  };
}
const overnight = visit('1', '2030-01-01T18:00Z', '2030-01-01T19:00Z');
const board: DispatchBoard = {
  timezone: 'Asia/Kolkata',
  start: '2030-01-02',
  days: 1,
  staff: [
    { id: 't', name: 'Dev' },
    { id: 'u', name: 'Asha' },
  ],
  jobs: [
    overnight,
    { ...overnight, visit: null, ticketId: '2', reference: 'SG-2' },
    visit('3', '2030-01-01T17:30Z', '2030-01-01T18:30Z'),
    visit('4', '2030-01-02T18:30Z', '2030-01-02T19:30Z'),
  ],
};
it('clips to local midnight and excludes travel and out-of-range alerts', () => {
  const view = plan(board, '', '', true);
  expect(view.minutes).toBe(30);
  expect(view.count).toBe(1);
  expect(view.demand).toBe(60);
  expect(view.rows.map((r) => [r.name, r.minutes])).toEqual([
    ['Asha', 0],
    ['Dev', 30],
  ]);
});
it('matches terms across fields without treating unassigned work as assigned', () => {
  expect(plan(board, 'noRth  cooling SG-1', '', false).count).toBe(1);
  expect(plan(board, 'North', '', false).waiting).toHaveLength(0);
  expect(plan(board, 'leak', 'u', false)).toMatchObject({ demand: 60, count: 0 });
});
