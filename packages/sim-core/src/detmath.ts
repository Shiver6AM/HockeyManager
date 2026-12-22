/**
 * exp, log, sin, cos and pow, spelled out.
 *
 * JavaScript leaves the last digit of these to the engine, and C# to its runtime, so the same league could
 * drift between Node versions, browsers and the Unity game. These are Sun's fdlibm routines, made of nothing
 * but + - * / and bit moves, which every machine rounds alike. The C# twin is season/core/Maths/JsMath.cs:
 * change neither without the other (season/core.tests checks them against the same numbers).
 *
 * The sim uses these for anything that can touch a league. `Math.sqrt`, `floor` and the rest are exact already.
 */
const f64 = new Float64Array(1);
const u32 = new Uint32Array(f64.buffer);
const LO = new Uint8Array(new Uint32Array([1]).buffer)[0] === 1 ? 0 : 1;
const HI = 1 - LO;

/** The top 32 bits, signed. */
function high(x: number): number {
  f64[0] = x;
  return u32[HI] | 0;
}
function low(x: number): number {
  f64[0] = x;
  return u32[LO];
}
function words(hi: number, lo: number): number {
  u32[HI] = hi >>> 0;
  u32[LO] = lo >>> 0;
  return f64[0];
}
const withHigh = (x: number, hi: number) => words(hi, low(x));
const noLow = (x: number) => words(high(x), 0);

const LN2_HI = 6.9314718036912381649e-1;
const LN2_LO = 1.90821492927058770002e-10;
const INV_LN2 = 1.442695040888963387;
const TWO54 = 18014398509481984;
const P1 = 1.66666666666666019037e-1;
const P2 = -2.77777777770155933842e-3;
const P3 = 6.61375632143793436117e-5;
const P4 = -1.6533902205465251539e-6;
const P5 = 4.13813679705723846039e-8;

export function exp(x: number): number {
  const top = high(x);
  const negative = top < 0;
  const hx = top & 0x7fffffff;
  if (hx >= 0x40862e42) {
    if (x !== x) return x;
    if (x > 7.09782712893383973096e2) return Infinity;
    if (x < -7.4513321910194110842e2) return 0;
  }
  let hi = 0;
  let lo = 0;
  let k = 0;
  if (hx > 0x3fd62e42) {
    if (hx < 0x3ff0a2b2) {
      if (x === 1) return Math.E;
      hi = negative ? x + LN2_HI : x - LN2_HI;
      lo = negative ? -LN2_LO : LN2_LO;
      k = negative ? -1 : 1;
    } else {
      k = Math.trunc(INV_LN2 * x + (negative ? -0.5 : 0.5));
      hi = x - k * LN2_HI;
      lo = k * LN2_LO;
    }
    x = hi - lo;
  } else if (hx < 0x3e300000) return 1 + x;
  const t = x * x;
  const c = x - t * (P1 + t * (P2 + t * (P3 + t * (P4 + t * P5))));
  if (k === 0) return 1 - ((x * c) / (c - 2) - x);
  const y = 1 - (lo - (x * c) / (2 - c) - hi);
  if (k === 1024) return y * 2 * 8.98846567431158e307;
  if (k >= -1021) return y * words(0x3ff00000 + (k << 20), 0);
  return y * words(0x3ff00000 + ((k + 1000) << 20), 0) * 9.33263618503218878990e-302;
}

export function log(x: number): number {
  let hx = high(x);
  let k = 0;
  if (hx < 0x00100000) {
    if (((hx & 0x7fffffff) | low(x)) === 0) return -Infinity;
    if (hx < 0) return NaN;
    k -= 54;
    x *= TWO54;
    hx = high(x);
  }
  if (hx >= 0x7ff00000) return x + x;
  k += (hx >> 20) - 1023;
  hx &= 0x000fffff;
  const up = (hx + 0x95f64) & 0x100000;
  x = withHigh(x, hx | (up ^ 0x3ff00000));
  k += up >> 20;
  const f = x - 1;
  if ((0x000fffff & (2 + hx)) < 3) {
    if (f === 0) return k === 0 ? 0 : k * LN2_HI + k * LN2_LO;
    const R = f * f * (0.5 - 0.33333333333333333 * f);
    return k === 0 ? f - R : k * LN2_HI - (R - k * LN2_LO - f);
  }
  const s = f / (2 + f);
  const z = s * s;
  const w = z * z;
  const t1 = w * (3.999999999940941908e-1 + w * (2.222219843214978396e-1 + w * 1.531383769920937332e-1));
  const t2 = z * (6.66666666666673513e-1 + w * (2.857142874366239149e-1 + w * (1.818357216161805012e-1 + w * 1.479819860511658591e-1)));
  const R = t2 + t1;
  if (((hx - 0x6147a) | (0x6b851 - hx)) > 0) {
    const hfsq = 0.5 * f * f;
    return k === 0 ? f - (hfsq - s * (hfsq + R)) : k * LN2_HI - (hfsq - (s * (hfsq + R) + k * LN2_LO) - f);
  }
  return k === 0 ? f - s * (f - R) : k * LN2_HI - (s * (f - R) - k * LN2_LO - f);
}

const PIO2_1 = 1.57079632673412561417;
const PIO2_1T = 6.07710050650619224932e-11;
const PIO2_2 = 6.0771005063039659766e-11;
const PIO2_2T = 2.02226624879595063154e-21;
const PIO2_3 = 2.0222662487111664558e-21;
const PIO2_3T = 8.47842766036889956997e-32;
/** The top words of the first 32 quarter turns. */
const QUARTERS = Array.from({ length: 32 }, (_, i) => high(((i + 1) * Math.PI) / 2));

/** x less its nearest quarter turns, as y0 + y1; returns how many (mod 4 is what matters). */
let y0 = 0;
let y1 = 0;
function reduce(x: number): number {
  const hx = high(x);
  const ix = hx & 0x7fffffff;
  if (ix <= 0x3fe921fb) {
    y0 = x;
    y1 = 0;
    return 0;
  }
  if (ix < 0x4002d97c) {
    const sign = hx > 0 ? 1 : -1;
    let z = x - sign * PIO2_1;
    const tail = ix !== 0x3ff921fb ? PIO2_1T : PIO2_2T;
    if (ix === 0x3ff921fb) z -= sign * PIO2_2;
    y0 = z - sign * tail;
    y1 = z - y0 - sign * tail;
    return sign;
  }
  // (Beyond half a million turns the original switches to a slower method; nothing here goes near that.)
  if (ix > 0x413921fb) throw new RangeError(`sin/cos of ${x}`);
  let t = Math.abs(x);
  const n = Math.trunc(t * 6.36619772367581382433e-1 + 0.5);
  let r = t - n * PIO2_1;
  let w = n * PIO2_1T;
  y0 = r - w;
  if (n >= 32 || ix === QUARTERS[n - 1]) {
    const j = ix >> 20;
    if (j - ((high(y0) >> 20) & 0x7ff) > 16) {
      t = r;
      w = n * PIO2_2;
      r = t - w;
      w = n * PIO2_2T - (t - r - w);
      y0 = r - w;
      if (j - ((high(y0) >> 20) & 0x7ff) > 49) {
        t = r;
        w = n * PIO2_3;
        r = t - w;
        w = n * PIO2_3T - (t - r - w);
        y0 = r - w;
      }
    }
  }
  y1 = r - y0 - w;
  if (hx < 0) {
    y0 = -y0;
    y1 = -y1;
    return -n;
  }
  return n;
}

function kernelSin(x: number, y: number): number {
  if ((high(x) & 0x7fffffff) < 0x3e400000) return x;
  const z = x * x;
  const v = z * x;
  const r = 8.33333333332248946124e-3 + z * (-1.98412698298579493134e-4 + z * (2.75573137070700676789e-6 + z * (-2.50507602534068634195e-8 + z * 1.58969099521155010221e-10)));
  return x - (z * (0.5 * y - v * r) - y - v * -1.66666666666666324348e-1);
}

function kernelCos(x: number, y: number): number {
  const ix = high(x) & 0x7fffffff;
  if (ix < 0x3e400000) return 1;
  const z = x * x;
  const r = z * (4.16666666666666019037e-2 + z * (-1.38888888888741095749e-3 + z * (2.48015872894767294178e-5 + z * (-2.75573143513906633035e-7 + z * (2.0875723212981748279e-9 + z * -1.13596475577881948265e-11)))));
  if (ix < 0x3fd33333) return 1 - (0.5 * z - (z * r - x * y));
  const qx = ix > 0x3fe90000 ? 0.28125 : words(ix - 0x00200000, 0);
  const iz = 0.5 * z - qx;
  return 1 - qx - (iz - (z * r - x * y));
}

export function sin(x: number): number {
  if (!Number.isFinite(x)) return NaN;
  const n = reduce(x) & 3;
  const r = n & 1 ? kernelCos(y0, y1) : y1 === 0 && n === 0 ? sinAlone(y0) : kernelSin(y0, y1);
  return n & 2 ? -r : r;
}

/** (With no tail to carry, the original rounds in a slightly different order.) */
function sinAlone(x: number): number {
  if ((high(x) & 0x7fffffff) < 0x3e400000) return x;
  const z = x * x;
  const v = z * x;
  const r = 8.33333333332248946124e-3 + z * (-1.98412698298579493134e-4 + z * (2.75573137070700676789e-6 + z * (-2.50507602534068634195e-8 + z * 1.58969099521155010221e-10)));
  return x + v * (-1.66666666666666324348e-1 + z * r);
}

export function cos(x: number): number {
  if (!Number.isFinite(x)) return NaN;
  const n = reduce(x) & 3;
  const r = n & 1 ? kernelSin(y0, y1) : kernelCos(y0, y1);
  return n === 1 || n === 2 ? -r : r;
}

/** x to the power y, for x >= 0 (nothing in the sim raises a negative number, except to squares: write x * x). */
export function pow(x: number, y: number): number {
  if (y === 0) return 1;
  if (x !== x || y !== y) return NaN;
  if (x < 0) throw new RangeError(`pow(${x}, ${y})`);
  const hy = high(y);
  const iy = hy & 0x7fffffff;
  if (!Number.isFinite(y)) return x === 1 ? NaN : x > 1 === y > 0 ? Infinity : 0;
  if (y === 1) return x;
  if (y === -1) return 1 / x;
  if (y === 2) return x * x;
  if (y === 0.5) return Math.sqrt(x);
  if (x === 0 || x === Infinity) return x === 0 === y > 0 ? 0 : Infinity;
  if (x === 1) return 1;

  let ax = x;
  let ix = high(x);
  let t1: number;
  let t2: number;
  if (iy > 0x41e00000) {
    if (iy > 0x43f00000) return x < 1 === hy < 0 ? Infinity : 0;
    if (ix < 0x3fefffff) return hy < 0 ? Infinity : 0;
    if (ix > 0x3ff00000) return hy > 0 ? Infinity : 0;
    const t = ax - 1;
    const w = t * t * (0.5 - t * (0.3333333333333333333333 - t * 0.25));
    const u = 1.44269502162933349609 * t;
    const v = t * 1.92596299112661746887e-8 - w * INV_LN2;
    t1 = noLow(u + v);
    t2 = v - (t1 - u);
  } else {
    let n = 0;
    if (ix < 0x00100000) {
      ax *= 9007199254740992;
      n -= 53;
      ix = high(ax);
    }
    n += (ix >> 20) - 0x3ff;
    const j = ix & 0x000fffff;
    ix = j | 0x3ff00000;
    let k = 0;
    if (j > 0x3988e) {
      if (j < 0xbb67a) k = 1;
      else {
        n += 1;
        ix -= 0x00100000;
      }
    }
    ax = withHigh(ax, ix);
    const bp = k ? 1.5 : 1;
    let u = ax - bp;
    let v = 1 / (ax + bp);
    const ss = u * v;
    const sh = noLow(ss);
    let th = words(((ix >> 1) | 0x20000000) + 0x00080000 + (k << 18), 0);
    let tl = ax - (th - bp);
    const sl = v * (u - sh * th - sh * tl);
    let s2 = ss * ss;
    let r = s2 * s2 * (5.99999999999994648725e-1 + s2 * (4.28571428578550184252e-1 + s2 * (3.33333329818377432918e-1 + s2 * (2.72728123808534006489e-1 + s2 * (2.30660745775561754067e-1 + s2 * 2.06975017800338417784e-1)))));
    r += sl * (sh + ss);
    s2 = sh * sh;
    th = noLow(3 + s2 + r);
    tl = r - (th - 3 - s2);
    u = sh * th;
    v = sl * th + tl * ss;
    const ph = noLow(u + v);
    const pl = v - (ph - u);
    const zh = 9.61796700954437255859e-1 * ph;
    const zl = -7.02846165095275826516e-9 * ph + pl * 9.61796693925975554329e-1 + (k ? 1.35003920212974897128e-8 : 0);
    const dp = k ? 5.84962487220764160156e-1 : 0;
    t1 = noLow(zh + zl + dp + n);
    t2 = zl - (t1 - n - dp - zh);
  }

  const yh = noLow(y);
  const pl = (y - yh) * t1 + y * t2;
  let ph = yh * t1;
  let z = pl + ph;
  const jz = high(z);
  const lz = low(z);
  if (jz >= 0x40900000) {
    if (((jz - 0x40900000) | lz) !== 0 || pl + 8.0085662595372944372e-17 > z - ph) return Infinity;
  } else if ((jz & 0x7fffffff) >= 0x4090cc00) {
    if (((jz - (0xc090cc00 | 0)) | lz) !== 0 || pl <= z - ph) return 0;
  }
  const i = jz & 0x7fffffff;
  let k = (i >> 20) - 0x3ff;
  let n = 0;
  if (i > 0x3fe00000) {
    n = jz + (0x00100000 >> (k + 1));
    k = ((n & 0x7fffffff) >> 20) - 0x3ff;
    const t = words(n & ~(0x000fffff >> k), 0);
    n = ((n & 0x000fffff) | 0x00100000) >> (20 - k);
    if (jz < 0) n = -n;
    ph -= t;
  }
  let t = noLow(pl + ph);
  const u = t * 6.93147182464599609375e-1;
  const v = (pl - (t - ph)) * 6.93147180559945286227e-1 + t * -1.90465429995776804525e-9;
  z = u + v;
  const w = v - (z - u);
  t = z * z;
  t1 = z - t * (P1 + t * (P2 + t * (P3 + t * (P4 + t * P5))));
  const r = (z * t1) / (t1 - 2) - (w + z * w);
  z = 1 - (r - z);
  const j = high(z) + (n << 20);
  // (Results too small for a normal number are scaled down in two steps.)
  if (j >> 20 <= 0) return n > -1022 ? z * words((0x3ff + n) << 20, 0) : z * words((0x3ff + n + 1000) << 20, 0) * 9.3326361850321887899e-302;
  return withHigh(z, j);
}
