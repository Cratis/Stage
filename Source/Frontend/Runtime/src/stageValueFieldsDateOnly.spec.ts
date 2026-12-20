// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { describe, expect, it } from 'vitest';
import { dateValue, pickerDate } from './StageValueFields';

describe('when showing a nested date-only value', () => {
    it.each(['0050-03-04', '0001-01-01', '2026-12-31'])('should show and keep %s unchanged', value => {
        const shown = pickerDate(value, false)!;
        expect(dateValue(shown, false)).toBe(value);
    });

    it('should show the stored year, not a year in the 1900s', () =>
        expect(pickerDate('0050-03-04', false)!.getFullYear()).toBe(50));
});
