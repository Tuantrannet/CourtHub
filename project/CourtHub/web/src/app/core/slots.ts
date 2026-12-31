import { Slot } from './models';

// Same limits as BookingRules in the API, which checks them again. Here they only decide what to offer.
const MIN_SLOTS = 2;
const MAX_SLOTS = 8;

/** Lengths (in half-hour slots) that can be booked from this slot without touching a taken one. */
export function lengthsFrom(slots: Slot[], start: number): number[] {
  let free = 0;
  while (free < MAX_SLOTS) {
    const slot = slots[start + free];
    if (!slot?.isFree) break;
    // A gap appears when the clocks change.
    if (free > 0 && slots[start + free - 1].endAt !== slot.startAt) break;
    free++;
  }
  const lengths: number[] = [];
  for (let length = MIN_SLOTS; length <= free; length++) lengths.push(length);
  return lengths;
}

export const priceOf = (slots: Slot[], start: number, length: number): number =>
  slots.slice(start, start + length).reduce((sum, slot) => sum + slot.price, 0);
