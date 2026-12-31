import { toMinutes } from './time';

/** What the API sends and expects. A weekday that is missing is a day the club is closed. */
export interface Schedule {
  days: {
    day: string;
    opensAt: string;
    closesAt: string;
    prices: { from: string; to: string; pricePerHour: number }[];
  }[];
}

/**
 * A day while it is being edited. Each price starts where the previous one ends, and the club closes when the
 * last one ends, so prices cannot leave a gap or overlap.
 */
export interface DayDraft {
  day: string;
  label: string;
  open: boolean;
  opensAt: string;
  bands: { to: string; pricePerHour: number | null }[];
}

const WEEK: [string, string][] = [
  ['Monday', 'Thứ Hai'],
  ['Tuesday', 'Thứ Ba'],
  ['Wednesday', 'Thứ Tư'],
  ['Thursday', 'Thứ Năm'],
  ['Friday', 'Thứ Sáu'],
  ['Saturday', 'Thứ Bảy'],
  ['Sunday', 'Chủ Nhật'],
];
const MAX_PRICE = 100_000_000;

export function toDrafts(schedule: Schedule): DayDraft[] {
  return WEEK.map(([day, label]) => {
    const saved = schedule.days.find((d) => d.day === day);
    return {
      day,
      label,
      open: !!saved,
      opensAt: saved?.opensAt ?? '06:00',
      bands: saved?.prices.map(({ to, pricePerHour }) => ({ to, pricePerHour })) ?? [
        { to: '22:00', pricePerHour: null },
      ],
    };
  });
}

export const startOfBand = (day: DayDraft, index: number): string =>
  index === 0 ? day.opensAt : day.bands[index - 1].to;

export function findProblem(day: DayDraft): string | null {
  if (!day.open) return null;
  for (const [index, band] of day.bands.entries()) {
    if (toMinutes(band.to) <= toMinutes(startOfBand(day, index)))
      return `${day.label}: giờ kết thúc phải sau giờ bắt đầu.`;
    const price = band.pricePerHour;
    if (price === null || !Number.isInteger(price) || price < 0 || price > MAX_PRICE)
      return `${day.label}: nhập giá mỗi giờ là số nguyên từ 0 đến 100.000.000.`;
  }
  return null;
}

/** Call only when findProblem returns null for every day. */
export function toSchedule(days: DayDraft[]): Schedule {
  return {
    days: days
      .filter((day) => day.open)
      .map((day) => ({
        day: day.day,
        opensAt: day.opensAt,
        closesAt: day.bands[day.bands.length - 1].to,
        prices: day.bands.map((band, index) => ({
          from: startOfBand(day, index),
          to: band.to,
          pricePerHour: band.pricePerHour!,
        })),
      })),
  };
}
