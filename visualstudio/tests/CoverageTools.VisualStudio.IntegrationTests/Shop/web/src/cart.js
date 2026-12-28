import { format } from './money.js';

export function total(lines) {
  return lines.reduce((sum, line) => sum + line.price * line.quantity, 0);
}

export function summary(lines) {
  if (lines.length === 0) {
    return 'Your cart is empty.';
  }
  const items = lines.length === 1 ? '1 item' : `${lines.length} items`;
  return `${items}, ${format(total(lines))}`;
}
