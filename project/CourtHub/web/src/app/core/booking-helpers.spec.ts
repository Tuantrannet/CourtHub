import { Slot } from './models';
import { DayDraft, findProblem, toDrafts, toSchedule } from './schedule';
import { lengthsFrom, priceOf } from './slots';
import { addDays, formatDay, formatRange, isDate, toClock, toMinutes, todayIn } from './time';

const VN = 'Asia/Ho_Chi_Minh';

describe('time', () => {
  it('uses the day of the club, not of the browser or UTC', () => {
    const now = new Date('2027-01-01T18:30:00Z');
    expect(todayIn(VN, now)).toBe('2027-01-02');
    expect(todayIn('America/New_York', now)).toBe('2027-01-01');
  });

  it('adds days across months and rejects impossible dates', () => {
    expect(addDays('2027-01-31', 1)).toBe('2027-02-01');
    expect(addDays('2027-03-01', -1)).toBe('2027-02-28');
    expect(isDate('2027-02-28')).toBe(true);
    for (const text of ['2027-02-30', '2027-13-01', 'hom-nay', '', undefined])
      expect(isDate(text)).toBe(false);
  });

  it('writes the end of the day as 24:00', () => {
    expect(formatRange('2027-01-02T15:00:00Z', '2027-01-02T17:00:00Z', VN)).toBe('22:00–24:00');
    expect(formatDay('2027-01-01T18:30:00Z', VN)).toMatch(/Bảy.*02\/01\/2027/);
    expect(toClock(toMinutes('23:30') + 30)).toBe('24:00');
  });
});

describe('slots', () => {
  const slots = (pattern: string): Slot[] =>
    [...pattern].map((c, i) => ({
      time: toClock(360 + i * 30),
      startAt: `t${i}`,
      endAt: `t${i + 1}`,
      price: i < 2 ? 40_000 : 60_000,
      isFree: c === '.',
    }));

  it('offers one to four hours and stops at a taken slot', () => {
    expect(lengthsFrom(slots('............'), 0)).toEqual([2, 3, 4, 5, 6, 7, 8]);
    expect(lengthsFrom(slots('...x....'), 0)).toEqual([2, 3]);
    expect(lengthsFrom(slots('...x....'), 2)).toEqual([]); // only half an hour left
    expect(lengthsFrom(slots('...x....'), 3)).toEqual([]);
    expect(lengthsFrom(slots('....'), 3)).toEqual([]); // closing time
  });

  it('does not join slots across a clock change', () => {
    const day = slots('....');
    day[2] = { ...day[2], startAt: 'later' };
    expect(lengthsFrom(day, 0)).toEqual([2]);
    expect(lengthsFrom(day, 1)).toEqual([]);
  });

  it('adds up prices of different bands', () => {
    expect(priceOf(slots('....'), 1, 3)).toBe(160_000);
  });
});

describe('schedule', () => {
  const saved = {
    days: [
      {
        day: 'Sunday',
        opensAt: '06:00',
        closesAt: '22:00',
        prices: [
          { from: '06:00', to: '17:00', pricePerHour: 80_000 },
          { from: '17:00', to: '22:00', pricePerHour: 120_000 },
        ],
      },
    ],
  };

  it('survives a round trip and treats missing days as closed', () => {
    const days = toDrafts(saved);
    expect(days.map((d) => d.open)).toEqual([false, false, false, false, false, false, true]);
    expect(days[6].label).toBe('Chủ Nhật');
    expect(toSchedule(days)).toEqual(saved);
  });

  it('moves the next price when a boundary moves, so there is never a gap', () => {
    const days = toDrafts(saved);
    days[6].bands[0].to = '18:00';
    expect(toSchedule(days).days[0].prices.map((p) => [p.from, p.to])).toEqual([
      ['06:00', '18:00'],
      ['18:00', '22:00'],
    ]);
  });

  it('reports wrong times and prices, but not on closed days', () => {
    const day = (change: Partial<DayDraft>): DayDraft => ({ ...toDrafts(saved)[6], ...change });
    expect(findProblem(day({}))).toBeNull();
    expect(findProblem(day({ opensAt: '17:00' }))).toContain('giờ kết thúc');
    for (const pricePerHour of [null, -1, 1.5, 100_000_001])
      expect(findProblem(day({ bands: [{ to: '22:00', pricePerHour }] }))).toContain('giá');
    expect(findProblem(day({ open: false, opensAt: '23:00' }))).toBeNull();
  });
});
