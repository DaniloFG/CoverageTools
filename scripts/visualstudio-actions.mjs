// What the Visual Studio scripts say to GitHub Actions.

/**
 * A line that Actions shows as an annotation of the run. `message` may have any text in it: what would end the
 * line, and start another command, is escaped.
 * @param {'error' | 'warning' | 'notice'} kind
 * @param {string} message
 * @returns {string}
 */
export function annotation(kind, message) {
  return `::${kind}::${message.replaceAll('%', '%25').replaceAll('\r', '%0D').replaceAll('\n', '%0A')}`;
}
