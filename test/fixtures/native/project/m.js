function pick(a, b) { return a ? b : a || b; } function pick2(x) { return [1, 2].map(v => v + x).filter(v => v > 1 ? true : false); }

const obj = { a: () => 1, b: () => 2 }; const other = [() => 1, () => 2, () => 3];

function sw(k) {
  switch (k) {
    case 1: return 'a';
    case 2: { const f = () => 'b'; return f(); }
    default: return k?.z ?? 'none';
  }
}

class C {
  constructor(n = 1) { this.n = n; }
  get v() { return this.n; }
  async w(x) {
    if (x && this.n > 0 || x === 3) { return 1; } else { return 2; }
  }
  never() {
    try { return JSON.parse('{'); } catch (e) { return null; }
  }
}
// comment

