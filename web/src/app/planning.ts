import { Availability, DispatchBoard } from './api/models';
import { instant, localTime } from './team';

export function plusDays(date: string, n: number) {
  const day = new Date(date + 'T00:00:00Z');
  day.setUTCDate(day.getUTCDate() + n);
  return day.toISOString().slice(0, 10);
}

export function plan(board: DispatchBoard, query: string, employee: string, byLoad: boolean) {
  const terms = query.toLowerCase().trim().split(/\s+/);
  const matching = board.jobs.filter((job) => {
    const text = [job.reference, job.issue, job.skills, job.visit?.area].join(' ').toLowerCase();
    return terms.every((term) => text.includes(term));
  });
  const waiting = matching.filter((job) => !job.visit);
  const days = Array.from({ length: Number(board.days) }, (_, i) => plusDays(board.start, i));
  const edges = [...days, plusDays(board.start, days.length)].map((date) =>
    Date.parse(instant(date + 'T00:00', board.timezone)),
  );
  const staff = board.staff.filter((person) => !employee || person.id === employee);
  const loads = new Map<string, number>();
  let count = 0;
  let minutes = 0;
  const visits = matching
    .flatMap((job) => {
      const v = job.visit;
      if (!v || (employee && v.technicianId !== employee)) return [];
      const start = Date.parse(v.startsAt);
      const end = Date.parse(v.endsAt);
      const duration = (Math.min(end, edges[days.length]) - Math.max(start, edges[0])) / 60000;
      if (duration <= 0) return [];
      count++;
      minutes += duration;
      loads.set(v.technicianId, (loads.get(v.technicianId) ?? 0) + duration);
      return [{ job, start, end, technician: v.technicianId }];
    })
    .sort((a, b) => a.start - b.start);
  const rows = staff.map((person) => ({ ...person, minutes: loads.get(person.id) ?? 0 }));
  if (byLoad) rows.sort((a, b) => a.minutes - b.minutes || a.name.localeCompare(b.name));
  const names = new Map(staff.map((person) => [person.id, person.name]));
  const clock = (time: number) =>
    localTime(new Date(time).toISOString(), board.timezone).slice(11, 16);
  const schedule = days.map((date, i) => {
    const slots = visits.filter((v) => v.start < edges[i + 1] && v.end > edges[i]);
    const entries = slots.map((slot) => {
      const start = Math.max(slot.start, edges[i]);
      const end = Math.min(slot.end, edges[i + 1]);
      return {
        job: slot.job,
        name: names.get(slot.technician) ?? 'Technician unavailable',
        from: clock(start),
        to: end === edges[i + 1] ? '24:00' : clock(end),
        continued: start > slot.start,
        continues: end < slot.end,
        minutes: (end - start) / 60000,
      };
    });
    return {
      date,
      slots,
      entries,
      minutes: entries.reduce((total, entry) => total + entry.minutes, 0),
    };
  });
  return {
    waiting,
    demand: waiting.reduce((sum, j) => sum + Number(j.duration), 0),
    count,
    minutes,
    rows,
    schedule,
  };
}

// The form accepts whole minutes. Round inward so a partial minute cannot
// place an appointment outside a server-provided opening.
export function openings(options: Availability[], duration: number, employee: string) {
  const length = duration * 60000;
  return options
    .filter((row) => !employee || row.employee === employee)
    .flatMap((row) =>
      row.windows.flatMap((window) => {
        const first = Math.ceil(Date.parse(window.start) / 60000) * 60000;
        const last = Math.floor((Date.parse(window.end) - length) / 60000) * 60000;
        if (!(first <= last)) return [];
        const choices = (first === last ? [first] : [first, last]).map((start) => ({
          start: new Date(start).toISOString(),
          end: new Date(start + length).toISOString(),
        }));
        return [{ employee: row.employee, name: row.name, first, choices }];
      }),
    )
    .sort((a, b) => a.first - b.first);
}
