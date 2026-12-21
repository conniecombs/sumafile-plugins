import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, mkdtempSync, readFileSync, renameSync, rmSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { parseArgs } from 'node:util';
import { exportPluginSet } from './package.mjs';
import { writeInventory } from './inventory.mjs';

const root = resolve(import.meta.dirname, '..');
const pin = JSON.parse(readFileSync(join(root, 'sdk.lock.json'), 'utf8'));
const cache = join(root, '.sdk');
const sdk = join(cache, 'SumaFile');
// The packaging contract expects this workspace's own backend binaries.
process.env.CARGO_TARGET_DIR = join(root, 'target');
const { values: options } = parseArgs({ options: {
  'sdk-only': { type: 'boolean' },
  'sdk-source': { type: 'string' },
  configuration: { type: 'string', default: 'Debug' },
  test: { type: 'boolean' },
  'check-only': { type: 'boolean' },
  output: { type: 'string' },
} });
const configuration = options.configuration;
assert(['Debug', 'Release'].includes(configuration), 'Use Debug or Release');
assert.equal(process.platform, 'win32', 'Build on Windows x64');
assert.equal(process.arch, 'x64');
assert.match(pin.commit, /^[0-9a-f]{40}$/);
const run = (program, ...args) => execFileSync(program, args, { cwd: root, stdio: 'inherit' });
const git = (cwd, ...args) => execFileSync('git', args, { cwd, encoding: 'utf8' }).trim();
function cleanHead(dir) {
  const head = git(dir, 'rev-parse', 'HEAD');
  assert.equal(git(dir, 'status', '--porcelain', '--untracked-files=all'), '',
    'Expected clean sources at ' + dir);
  return head;
}

// This checkout is an SDK input only. Never build the host application or read its plugin pin.
if (!existsSync(sdk)) {
  mkdirSync(cache, { recursive: true });
  const source = options['sdk-source'] ? resolve(options['sdk-source']) : pin.repository;
  const fresh = mkdtempSync(join(cache, 'fetch-'));
  try {
    git(fresh, 'init', '--quiet');
    git(fresh, 'fetch', '--no-tags', '--depth=1', '--', source, pin.commit);
    git(fresh, 'checkout', '--quiet', '--detach', pin.commit);
    renameSync(fresh, sdk);
  } finally {
    rmSync(fresh, { force: true, recursive: true, maxRetries: 3 });
  }
}
assert.equal(cleanHead(sdk), pin.commit, 'Use a fresh .sdk/SumaFile checkout for this SDK pin');
run('powershell.exe', '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File',
  'scripts/pack-sdk.ps1', '-HostRoot', sdk);
if (options['sdk-only']) process.exit(0);

const source = options['check-only'] ? null : cleanHead(root);
const solution = 'SumaFile.Plugins.sln';
run(process.execPath, 'scripts/check-plugin-protocols.mjs');
run('cargo', 'build', '--locked', '--workspace', ...(configuration === 'Release' ? ['--release'] : []));
run('dotnet', 'restore', solution, '--locked-mode');
run('dotnet', 'build', solution, '-c', configuration, '--no-restore');
if (options.test || options['check-only']) {
  run(process.execPath, '--test', 'scripts/check-plugin-protocols.test.mjs');
  run('cargo', 'fmt', '--all', '--', '--check');
  run('cargo', 'test', '--locked', '--workspace', '--all-features', '--no-fail-fast');
  run('cargo', 'clippy', '--locked', '--workspace', '--all-targets', '--all-features', '--', '-D', 'warnings');
  run('dotnet', 'test', solution, '-c', configuration, '--no-build', '--no-restore');
}
if (options['check-only']) process.exit(0);
assert.equal(cleanHead(root), source, 'Sources changed while building');
assert.equal(cleanHead(sdk), pin.commit);
const parent = join(root, 'artifacts');
mkdirSync(parent, { recursive: true });
const output = options.output ? resolve(options.output) : mkdtempSync(join(parent, configuration + '-'));
if (options.output) mkdirSync(output);
const sha256 = exportPluginSet(root, join(output, 'set'), configuration, source, pin.commit);
await writeInventory(root, sdk, configuration, output);
writeFileSync(join(output, 'set.sha256'), sha256 + '\n', { flag: 'wx' });
console.log('Plugin set', output, sha256);
