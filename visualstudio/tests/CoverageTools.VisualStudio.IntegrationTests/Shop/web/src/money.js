const symbols = { EUR: '\u20ac', USD: '$' };

export function format(amount, currency = 'USD') {
  const symbol = symbols[currency];
  if (!symbol) {
    throw new Error(`Unknown currency: ${currency}`);
  }
  return symbol + amount.toFixed(2);
}

export function parse(text) {
  const amount = Number(text.replace(/[^0-9.]/g, ''));
  if (Number.isNaN(amount)) {
    return null;
  }
  return amount;
}
