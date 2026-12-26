/**
 * The seconds of processor time that `fn` takes. For inputs whose size is there to show a cost that grows with
 * its square: unlike the time on the clock, this does not grow when the machine is busy with something else.
 */
export async function processorSeconds(fn: () => unknown): Promise<number> {
  const before = process.cpuUsage();
  await fn();
  const { user, system } = process.cpuUsage(before);
  return (user + system) / 1e6;
}
