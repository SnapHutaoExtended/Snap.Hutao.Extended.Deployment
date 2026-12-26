// Compatibility for already signed desktop releases. New downloads go directly to R2.
// This worker has no route for any account endpoint and never fetches the home origin.
const ORIGIN = 'https://hutao.example.org';
const STATIC = 'https://static-hutao.example.org';
const DOCS = 'https://docs.hutao.example.org';
const REPOSITORY = 'https://github.com/SnapHutaoExtended/Snap.Metadata.git';
const GIT_PREFIX = '/_assets/git/Snap.Metadata.git/';
const descriptors = new Set(['_assets/Snap.Hutao.Extended.appinstaller', '_assets/Snap.Furina.Client.appinstaller']);

function empty(status, headers = {}) {
  return new Response(null, { status, headers });
}

function language(header) {
  const tags = (header || '').toLowerCase().split(',').map(raw => {
    const [tag, q] = raw.trim().split(/\s*;\s*q=/);
    return [tag, q == null ? 1 : Number(q)];
  }).filter(([, q]) => q > 0 && q <= 1).sort((a, b) => b[1] - a[1]);
  for (const [locale] of tags) {
    if (/^zh-(tw|hk|mo|hant)(-|$)/.test(locale)) return 'tw';
    const part = locale.split('-')[0];
    if (part === 'ja') return 'jp';
    if (['zh', 'en', 'ru', 'id'].includes(part)) return part;
  }
  return 'zh';
}

function documentation(request, url) {
  let path = url.pathname.replace(/^\/docs(?=\/|$)/, '') || '/';
  if (/^\/(statements|advanced|features|development|blog|support-us|download|quick-start|project|i18n|community|menu)(?:\/|\.html$|$)/.test(path)) {
    path = '/' + language(request.headers.get('accept-language')) + path;
  }
  return empty(302, { Location: DOCS + path + url.search, Vary: 'Accept-Language', 'Cache-Control': 'no-store' });
}

function json(request, data) {
  return new Response(request.method === 'HEAD' ? null : JSON.stringify(data), {
    headers: { 'Content-Type': 'application/json; charset=utf-8', 'Cache-Control': 'no-store', 'Access-Control-Allow-Origin': '*' },
  });
}

async function patch(request, url, bucket) {
  const ua = request.headers.get('user-agent') || '';
  const legacySetup = /^Snap\.Hutao\.Remastered\.Deployment$/i.test(ua);
  const previous = legacySetup || /^(Snap Hutao\/|Snap\.Furina\.)/i.test(ua);
  const channel = url.searchParams.get('channel')?.toLowerCase() || (previous ? 'furina' : 'extended');
  if (channel !== 'extended' && channel !== 'furina') {
    return json(request, { data: null, code: 511003, retcode: 511003, message: 'Unknown release channel' });
  }
  const type = url.searchParams.get('type')?.toLowerCase();
  const installer = type === 'installer' || (type == null && legacySetup);
  const name = channel === 'extended' ? (installer ? 'installer' : 'hutao') : (installer ? 'furina-installer' : 'furina');
  const file = await bucket.get('patch/' + name + '.json');
  if (!file) return empty(503);
  const feed = await file.json();
  if (legacySetup) {
    for (const mirror of feed.data.mirrors) mirror.mirror_type = 'Direct';
  }
  return json(request, feed);
}

async function git(request, url) {
  // Only the read-only Git operations for this specific public repository are supported.
  // Clients using the current catalog talk directly to GitHub.
  const advertise = request.method === 'GET' && url.pathname === GIT_PREFIX + 'info/refs'
    && url.searchParams.get('service') === 'git-upload-pack';
  const pack = request.method === 'POST' && url.pathname === GIT_PREFIX + 'git-upload-pack'
    && request.headers.get('content-type') === 'application/x-git-upload-pack-request';
  if (!advertise && !pack) return empty(404);
  if (pack && (!request.headers.has('content-length') || Number(request.headers.get('content-length')) > 1048576)) {
    return empty(413);
  }
  const suffix = advertise ? '/info/refs?service=git-upload-pack' : '/git-upload-pack';
  const headers = new Headers({ 'User-Agent': 'git/2.43.0' });
  if (request.headers.get('git-protocol') === 'version=2') headers.set('Git-Protocol', 'version=2');
  if (pack) headers.set('Content-Type', 'application/x-git-upload-pack-request');
  const upstream = await fetch(REPOSITORY + suffix, {
    method: request.method, redirect: 'manual', headers, body: pack ? request.body : null,
  });
  const mime = advertise ? 'application/x-git-upload-pack-advertisement' : 'application/x-git-upload-pack-result';
  if (!upstream.ok || upstream.headers.get('content-type')?.split(';')[0] !== mime) return empty(502);
  return new Response(upstream.body, { headers: { 'Content-Type': mime, 'Cache-Control': 'no-store' } });
}

function objectKey(path) {
  if (path.startsWith('/_assets/raw/')) return 'static/raw/' + path.slice('/_assets/raw/'.length);
  if (path.startsWith('/_assets/static/')) return 'static/raw/' + path.slice('/_assets/static/'.length);
  if (path.startsWith('/_assets/metadata/')) return 'static/metadata/' + path.slice('/_assets/metadata/'.length);
  if (path.startsWith('/_assets/zip/')) return 'static/zip/' + path.slice('/_assets/zip/'.length);
  if (path === '/_assets/size.json') return 'static/size.json';
  if (path.startsWith('/_assets/') || path.startsWith('/static/') || path.startsWith('/_next/static/')) return path.slice(1);
  if (['/favicon.ico', '/extended-logo.png', '/github-mark.svg', '/css/style.css', '/img/GachaLog.png', '/img/SpiralAbyss.png'].includes(path)) return path.slice(1);
  return null;
}

async function asset(request, bucket, key) {
  if (!key || !/^[a-zA-Z0-9_./-]+$/.test(key) || key.includes('..')) return empty(404);
  if (descriptors.has(key)) {
    const xml = await bucket.get(key);
    if (!xml) return empty(404);
    // Old installers reject both redirects and descriptors that change the package authority.
    const doc = (await xml.text()).replaceAll(STATIC + '/_assets/', ORIGIN + '/_assets/');
    return new Response(request.method === 'HEAD' ? null : doc, { headers: {
      'Content-Type': 'application/appinstaller', 'Cache-Control': 'no-store',
      'Content-Length': String(new TextEncoder().encode(doc).length),
    } });
  }

  // For signed installers and MSIX, keep the original authority even for byte ranges.
  if (key.startsWith('_assets/')) {
    if (!/^_assets\/(Snap\.(Hutao\.Extended|Furina)[\w.]*_[0-9.]+_x64\.(exe|msix)|Microsoft\.VCLibs\.x64\.14\.00\.Desktop\.appx)$/.test(key)) return empty(404);
    const headers = new Headers();
    for (const name of ['range', 'if-range', 'if-none-match', 'if-modified-since']) {
      if (request.headers.has(name)) headers.set(name, request.headers.get(name));
    }
    const response = await fetch(STATIC + '/' + key, { method: request.method, headers, redirect: 'manual' });
    if (response.status >= 300 && response.status < 400 && response.status !== 304) return empty(502);
    return response;
  }

  if (key === 'static/size') {
    const data = await bucket.get(key);
    return data ? json(request, await data.json()) : empty(503);
  }
  return empty(302, { Location: STATIC + '/' + key, 'Cache-Control': 'no-store' });
}

export default {
  async fetch(request, env) {
    const url = new URL(request.url);
    if (url.origin !== ORIGIN) return empty(404);
    if (url.pathname.startsWith(GIT_PREFIX)) return git(request, url);
    if (request.method !== 'GET' && request.method !== 'HEAD') return empty(405, { Allow: 'GET, HEAD' });
    if (url.pathname === '/docs' || url.pathname.startsWith('/docs/') || url.pathname === '/statements/latest.html') {
      return documentation(request, url);
    }
    if (url.pathname === '/patch/hutao') return patch(request, url, env.ASSETS);
    if (url.pathname === '/git-repository/all') {
      const file = await env.ASSETS.get('git-repository/all.json');
      if (!file) return empty(503);
      const catalog = await file.json();
      const name = url.searchParams.get('name')?.toLowerCase();
      if (name) catalog.data = catalog.data.filter(repo => repo.name.toLowerCase().includes(name));
      return json(request, catalog);
    }
    return asset(request, env.ASSETS, objectKey(url.pathname));
  },
};
