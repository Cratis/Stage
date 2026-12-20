// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { afterAll, beforeAll, describe, expect, it } from 'vitest';
import { canonicalUtcInstant, localDateTimeInputValue } from './utcInstant';

describe('canonical UTC instants in a non-UTC zone', () => {
    const zone = process.env.TZ;
    beforeAll(() => {
        process.env.TZ = 'Europe/Oslo';
        expect(new Date(2026, 11, 31, 10, 30).getTimezoneOffset()).toBe(-60);
    });
    afterAll(() => {
        if (zone === undefined) delete process.env.TZ; else process.env.TZ = zone;
    });

    it.each([
        ['2026-12-31T10:30', '2026-12-31T09:30:00.0000000Z'],
        ['2026-12-31T10:30:45', '2026-12-31T09:30:45.0000000Z'],
        ['2026-12-31T10:30:00+01:00', '2026-12-31T09:30:00.0000000Z'],
        ['2026-12-31T09:30:00.000Z', '2026-12-31T09:30:00.0000000Z'],
        ['2026-12-31T09:30:45.1234567Z', '2026-12-31T09:30:45.1234567Z'],
        ['2026-01-01T10:00:00.1234567+01:00', '2026-01-01T09:00:00.1234567Z'],
        ['2026-12-31T23:30:00.9876543-01:00', '2027-01-01T00:30:00.9876543Z'],
        ['2026-12-31T09:30:45.12345Z', '2026-12-31T09:30:45.1234500Z'],
        ['2026-12-31T10:30:45.5+01:00', '2026-12-31T09:30:45.5000000Z'],
        ['not-a-date', 'not-a-date'],
        ['', ''],
    ])('should send %s as %s', (value, expected) => {
        expect(canonicalUtcInstant(value)).toBe(expected);
    });

    it('should send a picked Date as its canonical instant and leave an invalid one for the server', () => {
        expect(canonicalUtcInstant(new Date(2026, 11, 31, 10, 30, 45))).toBe('2026-12-31T09:30:45.0000000Z');
        const invalid = new Date(NaN);
        expect(canonicalUtcInstant(invalid)).toBe(invalid);
    });

    it.each([
        ['2026-12-31T09:30:45.0000000Z', '2026-12-31T10:30:45'],
        ['2026-12-31T10:30', '2026-12-31T10:30'],
        ['garbage', ''],
    ])('should show %s as local wall-clock %s', (value, expected) => {
        expect(localDateTimeInputValue(value)).toBe(expected);
    });
});
