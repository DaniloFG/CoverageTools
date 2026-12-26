/** An error a case ends in: its class, and its message with `${detail}` where the wording is the JSON or XML reader's own. */
export interface Failure { error: { type: string; message: string; detail?: string } }

/** Messages that repeat what the reader of the platform says; only what comes before is the engine's. */
const QUOTED = /^(Malformed or truncated JSON: |Malformed or truncated XML: |Malformed )([^]+)$/;

export function failureOf(e: unknown): Failure {
  if (!(e instanceof Error)) throw e;
  const quoted = QUOTED.exec(e.message);
  if (quoted === null) return { error: { type: e.name, message: e.message } };
  return { error: { type: e.name, message: `${quoted[1]}\${detail}`, detail: quoted[2] } };
}

/** What `make` returns, or the error it throws. */
export function failure<T>(make: () => T): T | Failure {
  try {
    return make();
  } catch (e) {
    return failureOf(e);
  }
}
