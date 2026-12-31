import { toSlug } from './slug';

describe('toSlug', () => {
  it.each([
    ['CLB Cầu Lông Ba Đình', 'clb-cau-long-ba-dinh'],
    ['  Sân  số 1!  ', 'san-so-1'],
    ['---', ''],
  ])('turns "%s" into "%s"', (text, slug) => expect(toSlug(text)).toBe(slug));
});
