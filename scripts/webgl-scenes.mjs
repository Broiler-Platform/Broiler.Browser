// The pages of src/Broiler.Browser.Core.Tests/WebGLScenes: fetches the libraries that two of them use, and takes Chromium's pictures.
//
//   node scripts/webgl-scenes.mjs fetch <folder>     puts babylon.js and pixi.min.js there, for BROILER_WEBGL_LIBRARIES
//   node scripts/webgl-scenes.mjs record <folder>    takes the pictures again, with the libraries in that folder. It needs Playwright
//                                                    and its Chromium (npm install playwright; npx playwright install chromium)
import { createHash } from 'node:crypto';
import fs from 'node:fs';
import http from 'node:http';
import { createRequire } from 'node:module';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { gunzipSync } from 'node:zlib';

// The packages as npm has them, each with the hash that npm publishes for it.
const libraries = [
  {
    package: 'https://registry.npmjs.org/babylonjs/-/babylonjs-9.40.0.tgz',
    sha512: '36yAKDF6YDdawH3mUYb9y+MGwWSR2/xnA2rAcpxm5F0vXQUpKjZoGDZkBJepp8ABqUR88UL6MyAKUZjI1i0h8w==',
    file: 'package/babylon.js',
  },
  {
    package: 'https://registry.npmjs.org/pixi.js/-/pixi.js-8.24.0.tgz',
    sha512: '7RiwAqZAtePa9t52rQkeP/thD6uvfo+mN3/ysJAdTvfYmYhB9Oe7DtDrQ0CZrM03j4dVUC5UbI2VBtGFY1potw==',
    file: 'package/dist/pixi.min.js',
  },
];
const scenes = path.join(path.dirname(fileURLToPath(import.meta.url)), '../src/Broiler.Browser.Core.Tests/WebGLScenes');

/** Takes one file out of a tar archive: blocks of 512 bytes, a header before each file. */
function takeFile(archive, name) {
  for (let at = 0; at + 512 <= archive.length && archive[at] !== 0;) {
    const text = (from, length) => archive.toString('latin1', at + from, at + from + length).replace(/\0[^]*$/, '');
    const size = parseInt(text(124, 12), 8);
    const prefix = text(345, 155);
    if ((prefix ? prefix + '/' : '') + text(0, 100) === name) return archive.subarray(at + 512, at + 512 + size);
    at += 512 + Math.ceil(size / 512) * 512;
  }
  throw new Error(`The package has no ${name}.`);
}

async function fetchLibraries(folder) {
  fs.mkdirSync(folder, { recursive: true });
  await Promise.all(libraries.map(async library => {
    const answer = await fetch(library.package);
    if (!answer.ok) throw new Error(`${library.package}: HTTP ${answer.status}`);
    const bytes = Buffer.from(await answer.arrayBuffer());
    const hash = createHash('sha512').update(bytes).digest('base64');
    if (hash !== library.sha512) throw new Error(`${library.package} is not the package that was expected: sha512-${hash}`);
    const target = path.join(folder, path.basename(library.file));
    fs.writeFileSync(target, takeFile(gunzipSync(bytes), library.file));
    console.log(target);
  }));
}

async function record(folder) {
  const { chromium } = createRequire(import.meta.url)('playwright');
  const server = http.createServer((request, answer) => {
    const name = path.basename(new URL(request.url, 'http://localhost').pathname);
    const file = [scenes, folder].map(it => path.join(it, name)).find(it => fs.existsSync(it));
    answer.writeHead(file ? 200 : 404, { 'content-type': name.endsWith('.js') ? 'text/javascript' : 'text/html' });
    answer.end(file ? fs.readFileSync(file) : '');
  }).listen(0, '127.0.0.1');

  // SwiftShader, Chromium's own software driver, for the same picture on every machine.
  const browser = await chromium.launch({ args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'] });
  console.log(`Chromium ${browser.version()}`);
  for (const file of fs.readdirSync(scenes).filter(it => it.endsWith('.html'))) {
    const page = await browser.newPage({ viewport: { width: 400, height: 300 }, deviceScaleFactor: 1 });
    page.on('pageerror', error => console.log(`  ${file}: ${error.message}`));
    await page.goto(`http://127.0.0.1:${server.address().port}/${file}`);
    await page.waitForFunction(() => location.hash === '#done', null, { timeout: 60000 });
    await page.screenshot({ path: path.join(scenes, 'chromium', file.replace('.html', '.png')) });
    console.log(file);
    await page.close();
  }
  await browser.close();
  server.close();
}

const [command, folder] = process.argv.slice(2);
if (!folder || !['fetch', 'record'].includes(command)) {
  console.error('node scripts/webgl-scenes.mjs fetch|record <folder of the libraries>');
  process.exit(1);
}
await (command === 'fetch' ? fetchLibraries(folder) : record(folder));
