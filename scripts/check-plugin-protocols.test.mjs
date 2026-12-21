import assert from 'node:assert/strict';
import { test } from 'node:test';
import { checkPluginProtocols, readSource } from './check-plugin-protocols.mjs';

function replaceJson(file, change) {
  return (path) => {
    const source = readSource(path);
    if (path !== file) return source;
    const json = JSON.parse(source);
    change(json);
    return JSON.stringify(json);
  };
}

test('all plugin protocols match their handlers and clients', () => checkPluginProtocols());

test('a new SDK archive method needs a 7-Zip handler', () => {
  const read = replaceJson('.sdk/SumaFile/ipc/schema/plugin/v1/protocol.json', (host) => {
    host.archiveEngineMethods['archive.test'] = {};
  });
  assert.throws(() => checkPluginProtocols(read), /Missing literal archive\.test in plugins\/sevenzip/);
});

test('a Remote method cannot reference a missing event', () => {
  const read = replaceJson('plugins/remote/protocol.json', ({ methods }) => {
    Object.values(methods)[0].emits = 'missing';
  });
  assert.throws(() => checkPluginProtocols(read), /undocumented event missing/);
});

test('a Git method must appear in the managed client as well as the backend', () => {
  const read = (path) => path.endsWith('/GitProtocol.cs') ? '' : readSource(path);
  assert.throws(() => checkPluginProtocols(read), /Missing literal .* in .*GitProtocol\.cs/);
});

test('documented error text must come from a listed source', () => {
  const read = replaceJson('plugins/git/protocol.json', ({ errors }) => {
    Object.values(errors)[0].text = 'This exact phrase is absent';
  });
  assert.throws(() => checkPluginProtocols(read), /Missing text for/);
});

test('the Auto-Tagger is an optional UI using the pinned host SDK', () => {
  const file = 'plugins/intelligent-auto-tagger/plugin.json';
  const stale = replaceJson(file, manifest => { manifest.sdkVersion = '0.0.0'; });
  assert.throws(() => checkPluginProtocols(stale), /Mismatched SDK for com\.sumafile\.intelligentautotagger/);
  const bundled = replaceJson(file, manifest => { manifest.backend = { executable: 'unexpected.exe' }; });
  assert.throws(() => checkPluginProtocols(bundled), /Unexpected backend for com\.sumafile\.intelligentautotagger/);
});
