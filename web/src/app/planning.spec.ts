import { DispatchBoard, Assignment } from './api/models';
import { openings, plan } from './planning';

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
it('splits an overnight visit without counting it twice in a week', () => {
  const view = plan({ ...board, start: '2030-01-01', days: 7, jobs: [overnight] }, '', '', false);
  expect(view.count).toBe(1);
  expect(view.minutes).toBe(60);
  expect(view.schedule[0].entries[0]).toMatchObject({
    name: 'Dev',
    from: '23:30',
    to: '24:00',
    continues: true,
    minutes: 30,
  });
  expect(view.schedule[1].entries[0]).toMatchObject({
    from: '00:00',
    to: '00:30',
    continued: true,
    minutes: 30,
  });
});
it('orders the agenda by instant and excludes visits ending at the day boundary', () => {
  const view = plan({ ...board, start: '2030-01-01', days: 7 }, '', '', false);
  expect(view.schedule[0].entries.map((e) => e.job.reference)).toEqual(['SG-3', 'SG-1']);
  expect(view.schedule[1].entries).toHaveLength(1);
});
const free = (employee: string, start: string, end: string) => ({
  employee,
  name: employee,
  reason: null,
  windows: [{ start, end }],
});
it('compares openings by instant, preserving server rank on ties', () => {
  const list = [
    free('z', '2030-01-02T04:00Z', '2030-01-02T05:00Z'),
    free('a', '2030-01-02T04:00Z', '2030-01-02T05:00Z'),
    free('b', '2030-01-02T09:00+05:30', '2030-01-02T11:00+05:30'),
  ];
  expect(openings(list, 60, '').map((w) => w.name)).toEqual(['b', 'z', 'a']);
  expect(openings(list, 60, 'z')[0].choices).toHaveLength(1);
  expect(openings(list, 61, 'z')).toHaveLength(0);
});
it('rounds inward and keeps a full visit inside an overnight opening', () => {
  const result = openings([free('a', '2030-01-01T23:00:10Z', '2030-01-02T00:30:45Z')], 60, '');
  expect(result[0].choices).toEqual([
    { start: '2030-01-01T23:01:00.000Z', end: '2030-01-02T00:01:00.000Z' },
    { start: '2030-01-01T23:30:00.000Z', end: '2030-01-02T00:30:00.000Z' },
  ]);
});
