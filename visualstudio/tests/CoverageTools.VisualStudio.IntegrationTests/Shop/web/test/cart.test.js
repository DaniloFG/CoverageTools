import assert from 'node:assert';
import { test } from 'node:test';
import { summary, total } from '../src/cart.js';

const tea = { price: 3.5, quantity: 2 };
const cup = { price: 8, quantity: 1 };

test('adds up the lines', () => {
  assert.strictEqual(total([tea, cup]), 15);
});

test('says how many items there are', () => {
  assert.strictEqual(summary([tea, cup]), '2 items, $15.00');
});
