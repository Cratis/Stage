// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

const canonical = /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d{7}Z$/;
const offsetless = /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}(:\d{2}(\.\d{1,3})?)?$/;
const withOffset = /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}(:\d{2}(\.\d{1,7})?)?(Z|[+-]\d{2}:\d{2})$/;
const offsetFraction = /\.(\d{1,7})(?=Z$|[+-]\d{2}:\d{2}$)/;

function widen(date: Date): string {
    return date.toISOString().replace(/\.(\d{3})Z$/, '.$10000Z');
}

/**
 * The canonical UTC instant (`2026-12-31T09:30:45.0000000Z`) the server's strict round-trip format accepts.
 *
 * Offsetless text is the browser's local wall-clock time (daylight-saving gaps and overlaps resolve as `new Date` does).
 * Text that is already canonical is returned unchanged so no precision is lost. Anything that is not a
 * recognizable instant is returned unchanged so the server's verdict stays authoritative.
 */
export function canonicalUtcInstant(value: unknown): unknown {
    if (value instanceof Date) return Number.isNaN(value.getTime()) ? value : widen(value);
    if (typeof value !== 'string' || canonical.test(value)) return value;
    if (withOffset.test(value)) return withFraction(value);
    if (!offsetless.test(value)) return value;
    const parsed = new Date(value);
    return Number.isNaN(parsed.getTime()) ? value : widen(parsed);
}

// Offsets are whole minutes, so shifting to UTC never touches the fraction: normalize whole seconds and keep every fractional digit.
function withFraction(value: string): string {
    const digits = offsetFraction.exec(value)?.[1] ?? '';
    const parsed = new Date(value.replace(offsetFraction, ''));
    return Number.isNaN(parsed.getTime()) ? value : parsed.toISOString().replace(/\.\d{3}Z$/, `.${digits.padEnd(7, '0')}Z`);
}

const pad = (value: number, length = 2) => String(value).padStart(length, '0');

/** The local wall-clock text (`YYYY-MM-DDTHH:mm:ss`) of an instant, for a `datetime-local` control; empty when it is not one. */
export function localDateTimeInputValue(value: unknown): string {
    if (typeof value === 'string' && offsetless.test(value)) return value.slice(0, 19);
    const date = value instanceof Date ? value : typeof value === 'string' && (canonical.test(value) || withOffset.test(value)) ? new Date(value) : undefined;
    if (!date || Number.isNaN(date.getTime())) return '';
    return `${pad(date.getFullYear(), 4)}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}T${pad(date.getHours())}:${pad(date.getMinutes())}:${pad(date.getSeconds())}`;
}
