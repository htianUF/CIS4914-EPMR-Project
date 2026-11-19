// Validate at the server boundary: clients can bypass Unity validation.
export const isObject = (value: unknown): value is Record<string, unknown> =>
  value !== null && typeof value === "object" && !Array.isArray(value);
export const isInteger = (value: unknown, min = 0, max = 2147483647): value is number =>
  typeof value === "number" && Number.isInteger(value) && value >= min && value <= max;
const nonnegative = (value: unknown): value is number =>
  typeof value === "number" && Number.isFinite(value) && value >= 0;

export function validSessionUpload(value: unknown): boolean {
  if (!isObject(value) || !isObject(value.session) ||
    !Array.isArray(value.short_presses) || !Array.isArray(value.long_presses)) return false;
  const s = value.session;
  if (typeof s.client_session_id !== "string" ||
    !/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(s.client_session_id) ||
    typeof s.datetime !== "string" || !/^\d{4}-\d{2}-\d{2}T.*(?:Z|[+-]\d{2}:\d{2})$/.test(s.datetime) ||
    !Number.isFinite(Date.parse(s.datetime)) ||
    !isInteger(s.total_notes_spawned) || !isInteger(s.total_notes_pressed) ||
    !isInteger(s.offnote_hits) || !isInteger(s.speed_level, 0, 9) ||
    !isInteger(s.strength_level)) return false;
  const hits = value.short_presses.length + value.long_presses.length;
  if (hits > s.total_notes_spawned || hits > s.total_notes_pressed ||
    s.offnote_hits > s.total_notes_pressed - hits) return false;
  const validPress = (p: unknown): p is Record<string, unknown> =>
    isObject(p) && isInteger(p.song_id, 1) && isInteger(p.lane, 0, 3) &&
    nonnegative(p.start_time) &&
    Date.parse(s.datetime as string) + p.start_time * 1000 <= 253402300799000;
  return value.short_presses.every(p => validPress(p) && nonnegative(p.accuracy) && p.accuracy <= 0.8) &&
    value.long_presses.every(p => validPress(p) &&
      nonnegative(p.duration) && nonnegative(p.max_force) && nonnegative(p.avg_force) &&
      p.max_force <= 2147483645 &&
      nonnegative(p.seconds_sustained_above_target_force) &&
      p.seconds_sustained_above_target_force <= p.duration + 1e-9);
}
