/**
 * The page the match runs in (match/unity, built for the web). It gets the build, checks it is the one this site was
 * published with, keeps it so it's only downloaded once, and starts it.
 *
 * build.json says what to get: `npm run ice` writes it. The files come from GitHub, not from this site's server, whose
 * bandwidth is paid for; on localhost a build made here is used if there is one.
 */
const $ = (id) => document.getElementById(id);
const league = new URLSearchParams(location.search).get('league') ?? '';
const home = /^[\w-]{1,64}$/.test(league) ? `/league/${league}/play` : '/';
$('back').href = home;

/** Something to tell the person, rather than a fault. */
class Told extends Error {}

const TYPES = { loader: 'text/javascript', framework: 'text/javascript', data: 'application/octet-stream', code: 'application/wasm' };
const SHELF = 'hockeygm-ice';

const hex = (bytes) => [...new Uint8Array(bytes)].map((b) => b.toString(16).padStart(2, '0')).join('');
const isRight = async (bytes, file) => bytes.byteLength === file.size && hex(await crypto.subtle.digest('SHA-256', bytes)) === file.sha256;

/** The browser's own store for the files. Without one (private windows, some settings) they're downloaded each time. */
async function shelf() {
  try {
    return await caches.open(SHELF);
  } catch {
    return null;
  }
}

async function download(url, progress) {
  // (Our own server compresses what it sends, and these are compressed already.)
  const headers = url.startsWith('https:') ? undefined : { 'x-no-compression': '1' };
  const res = await fetch(url, { credentials: 'omit', referrerPolicy: 'no-referrer', headers });
  if (!res.ok || !res.body) throw new Error(`${url}: ${res.status}`);
  const parts = [];
  const reader = res.body.getReader();
  for (;;) {
    const { done, value } = await reader.read();
    if (done) break;
    parts.push(value);
    progress(value.length);
  }
  return new Blob(parts).arrayBuffer();
}

/** One file of the build, unpacked, as an address the loader can open. */
async function get(kind, file, sources, kept, progress) {
  const key = `/ice/build/${file.name}`;
  let bytes = null;
  const had = await kept?.match(key);
  if (had) {
    bytes = await had.arrayBuffer();
    if (await isRight(bytes, file)) progress(file.size);
    else bytes = null;
  }
  let why = null;
  for (const from of bytes ? [] : sources) {
    let got = 0;
    try {
      const b = await download(from + file.name, (n) => progress(n, (got += n)));
      if (!(await isRight(b, file))) throw new Error(`${from + file.name} isn't the file this site expects`);
      bytes = b;
      try {
        await kept?.put(key, new Response(b));
      } catch {
        // No room to keep it: it's downloaded again next time.
      }
      break;
    } catch (e) {
      why = e;
      progress(-got);
    }
  }
  if (!bytes) throw new Told("The match couldn't be downloaded. Check your connection and try again.", { cause: why });
  const plain = await new Response(new Blob([bytes]).stream().pipeThrough(new DecompressionStream('gzip'))).arrayBuffer();
  return URL.createObjectURL(new Blob([plain], { type: TYPES[kind] }));
}

function say(text, small = '') {
  $('said').textContent = text;
  $('small').textContent = small;
}

function way(text, act) {
  const b = document.createElement('button');
  b.textContent = text;
  b.addEventListener('click', act);
  $('ways').prepend(b);
}

let stopped = false;
function trouble(text) {
  stopped = true;
  $('cover').hidden = false;
  $('bar').hidden = true;
  say(text);
  if (!$('ways').querySelector('button')) way('Try again', () => location.reload());
}

/** What the match asks of this page (match/unity/Assets/Match/Plugins/Site.jslib). */
let busy = false;
window.hgm = {
  leave: () => location.assign(home),
  busy: (now) => (busy = now),
};
// A league game that's closed part way starts over, so ask first.
addEventListener('beforeunload', (e) => {
  if (busy) e.preventDefault();
});
// The right and middle buttons shoot and handle the puck here.
addEventListener('contextmenu', (e) => e.preventDefault());
addEventListener('mousedown', (e) => e.button === 1 && e.preventDefault());

async function start() {
  if (!window.WebAssembly || !window.DecompressionStream || !window.crypto?.subtle || !document.createElement('canvas').getContext('webgl2'))
    throw new Told("This browser can't run the match. Use an up-to-date Chrome, Edge, Firefox or Safari, with graphics acceleration on.");
  if (league) {
    const me = await fetch('/trpc/auth.me').then((r) => r.json(), () => null);
    if (!me) throw new Told("Can't reach the website. Check your connection and try again.");
    if (!me.result?.data) throw new Told('Sign in to the website first, then press Play again.');
  }
  const build = await fetch('build.json', { cache: 'no-cache' }).then((r) => r.json());
  const here = ['localhost', '127.0.0.1'].includes(location.hostname);
  const sources = [...(here ? ['build/'] : []), build.from].filter(Boolean);
  const kept = await shelf();

  const files = Object.entries(build.files);
  const total = files.reduce((n, [, f]) => n + f.size, 0);
  const mb = (n) => (n / 1e6).toFixed(0);
  let got = 0;
  const progress = (n) => {
    got += n;
    if (stopped) return;
    $('bar').value = (got / total) * 0.7;
    say('Getting the rink ready…', `${mb(got)} of ${mb(total)} MB. It's kept for next time.`);
  };
  const urls = Object.fromEntries(await Promise.all(files.map(async ([kind, f]) => [kind, await get(kind, f, sources, kept, progress)])));
  // Older builds aren't needed any more.
  const wanted = new Set(files.map(([, f]) => `/ice/build/${f.name}`));
  for (const old of (await kept?.keys()) ?? []) if (!wanted.has(new URL(old.url).pathname)) await kept.delete(old);

  say('Flooding the ice…');
  await new Promise((done, failed) => {
    const s = document.createElement('script');
    s.src = urls.loader;
    s.onload = done;
    s.onerror = () => failed(new Error('The loader did not load'));
    document.head.append(s);
  });
  const rink = $('rink');
  // A very big or very sharp screen is drawn at about 2560 by 1440 and stretched, to keep it smooth.
  const sharp = Math.min(devicePixelRatio || 1, Math.sqrt((2560 * 1440) / Math.max(1, innerWidth * innerHeight)));
  await window.createUnityInstance(
    rink,
    {
      dataUrl: urls.data,
      frameworkUrl: urls.framework,
      codeUrl: urls.code,
      streamingAssetsUrl: 'StreamingAssets',
      companyName: 'Hockey GM',
      productName: 'Hockey GM',
      productVersion: build.version,
      devicePixelRatio: sharp,
      webglContextAttributes: { powerPreference: 'high-performance' },
      showBanner: (text, type) => (type === 'error' ? trouble(`The match stopped: ${text}`) : console.warn(text)),
    },
    (p) => ($('bar').value = 0.7 + p * 0.3),
  );
  for (const url of Object.values(urls)) URL.revokeObjectURL(url);
  $('cover').hidden = true;
  rink.focus();
  rink.addEventListener('pointerdown', () => rink.focus());
}

function go() {
  start().catch((e) => {
    console.error(e);
    trouble(e instanceof Told ? e.message : "The match couldn't start. Try again.");
  });
}

if (matchMedia('(any-pointer: fine)').matches) go();
else {
  $('bar').hidden = true;
  say('The match needs a computer: a keyboard and mouse, or a gamepad.');
  way('Try anyway', (e) => {
    e.target.remove();
    $('bar').hidden = false;
    go();
  });
}
