import { Slot } from './models';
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
