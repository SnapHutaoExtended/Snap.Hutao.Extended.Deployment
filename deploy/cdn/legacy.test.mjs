import { test } from 'node:test';
import assert from 'node:assert/strict';
import worker from './legacy.mjs';

const home = 'https://hutao.example.org';
const cdn = 'https://static-hutao.example.org';
const docs = 'https://docs.hutao.example.org';
const git = 'https://github.com/SnapHutaoExtended/Snap.Metadata.git';
const env = { ASSETS: { async get(key) {
  if (key === 'git-repository/all.json') return Response.json({ data: [{ name: 'Snap.Metadata', https_url: git }] });
  if (key.startsWith('patch/')) return Response.json({ key, data: { mirrors: [{ mirror_type: 'direct' }] } });
  if (key === 'static/size') return Response.json({ data: { original_full: 42 } });
  if (key.endsWith('.appinstaller')) return new Response(cdn + '/_assets/app.msix');
  return null;
} } };
const ask = (path, headers = {}) => worker.fetch(new Request(home + path, { headers }), env);

test('legacy routes serve public content only', async () => {
  for (const path of ['/api/web/auth/session', '/doc/index.html', '/_assets/config.env', '/_assets/git/Snap.Metadata.git/HEAD']) {
    assert.equal((await ask(path)).status, 404);
  }
  assert.equal((await worker.fetch(new Request(cdn + '/docs/'), env)).status, 404);
  assert.equal((await worker.fetch(new Request(home + '/static/size', { method: 'POST' }), env)).status, 405);
});

test('release channels keep existing installers and clients on the right identity', async () => {
  for (const [suffix, userAgent, expected, type] of [
    ['', 'Mozilla/5.0', 'hutao', 'direct'],
    ['?channel=extended', 'Snap Hutao/2.1.4', 'hutao', 'direct'],
    ['?channel=extended&type=installer', 'Mozilla/5.0', 'installer', 'direct'],
    ['', 'Snap Hutao/2.1.0', 'furina', 'direct'],
    ['', 'Snap.Hutao.Remastered.Deployment', 'furina-installer', 'Direct'],
    ['?channel=furina&type=installer', 'Mozilla/5.0', 'furina-installer', 'direct'],
  ]) {
    const result = await (await ask('/patch/hutao' + suffix, { 'User-Agent': userAgent })).json();
    assert.equal(result.key, 'patch/' + expected + '.json');
    assert.equal(result.data.mirrors[0].mirror_type, type);
  }
  assert.equal((await (await ask('/patch/hutao?channel=bad')).json()).retcode, 511003);
});

test('legacy installer sees its original authority and retains Range without forwarding user credentials', async t => {
  const descriptor = await ask('/_assets/Snap.Hutao.Extended.appinstaller');
  assert.equal(descriptor.status, 200);
  assert.equal(await descriptor.text(), home + '/_assets/app.msix');
  const names = ['Snap.Hutao.Extended_2.1.5.0_x64.msix', 'Snap.Hutao.Extended.Deployment_1.0.4_x64.exe',
    'Microsoft.VCLibs.x64.14.00.Desktop.appx', 'Snap.Furina.Client_2.1.0.0_x64.msix'];
  t.mock.method(globalThis, 'fetch', async (url, options) => {
    assert.ok(url.startsWith(cdn + '/_assets/'));
    assert.deepEqual([...options.headers.keys()], ['range']);
    return new Response('X', { status: 206, headers: { 'Content-Range': 'bytes 0-0/10' } });
  });
  for (const name of names) {
    const result = await ask('/_assets/' + name, { Range: 'bytes=0-0', Cookie: 'fixture=none', Authorization: 'unused' });
    assert.equal(result.status, 206);
    assert.equal(result.headers.get('Content-Range'), 'bytes 0-0/10');
  }
});

test('documentation follows the selected language, paths and query strings', async () => {
  for (const [header, locale] of [['zh-Hant-TW', 'tw'], ['ja-JP', 'jp'], ['de, en;q=0.9, id;q=0.2', 'en'], ['*', 'zh']]) {
    const result = await ask('/docs/statements/tos.html?ref=desktop', { 'Accept-Language': header });
    assert.equal(result.headers.get('Location'), docs + '/' + locale + '/statements/tos.html?ref=desktop');
  }
  assert.equal((await ask('/docs/ru/')).headers.get('Location'), docs + '/ru/');
  assert.equal((await ask('/docs')).headers.get('Location'), docs + '/');
});

test('metadata, archives, images and catalog do not require a local origin', async () => {
  assert.equal((await (await ask('/static/size')).json()).data.original_full, 42);
  for (const [path, target] of [
    ['/_assets/static/ItemIcon/item.png','/static/raw/ItemIcon/item.png'],
    ['/_assets/raw/ItemIcon/item.png','/static/raw/ItemIcon/item.png'],
    ['/static/zip/ItemIcon.zip','/static/zip/ItemIcon.zip'],
    ['/_assets/metadata/Genshin/EN/Meta.json','/static/metadata/Genshin/EN/Meta.json'],
  ]) assert.equal((await ask(path)).headers.get('Location'), cdn + target);
  assert.equal((await (await ask('/git-repository/all')).json()).data[0].https_url, git);
  assert.equal((await (await ask('/git-repository/all?name=missing')).json()).data.length, 0);
});

test('previously saved Git URLs can only contact the public metadata snapshot', async t => {
  const type = 'application/x-git-upload-pack-advertisement';
  t.mock.method(globalThis, 'fetch', async (url, options) => {
    assert.equal(url, git + '/info/refs?service=git-upload-pack');
    assert.equal(options.headers.has('Authorization'), false);
    assert.equal(options.headers.has('Cookie'), false);
    return new Response('fixture', { headers: { 'Content-Type': type } });
  });
  const response = await ask('/_assets/git/Snap.Metadata.git/info/refs?service=git-upload-pack', { Cookie: 'fixture=none' });
  assert.equal(response.status, 200);
  assert.equal(response.headers.get('Content-Type'), type);
  assert.equal((await ask('/_assets/git/Snap.Metadata.git/info/refs?service=git-receive-pack')).status, 404);
});
