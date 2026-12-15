import { createDecipheriv, createHash } from 'node:crypto';
import { readFileSync, writeFileSync, mkdirSync } from 'node:fs';

const packet = readFileSync('delivery.bin');
const key = Buffer.from(process.env.DELIVERY_KEY, 'base64');
const cipher = createDecipheriv('aes-256-gcm', key, packet.subarray(0, 12));
cipher.setAuthTag(packet.subarray(12, 28));
const {tag, notes, files} = JSON.parse(Buffer.concat([cipher.update(packet.subarray(28)), cipher.final()]));
if (!/^v\d+\.\d+\.\d+$/.test(tag) || !notes.trim()) throw Error('Invalid release');
const version = tag.slice(1);
const latest = process.env.LATEST;
if (latest) {
  const a = version.split('.').map(Number), b = latest.slice(1).split('.').map(Number);
  const i = a.findIndex((v,j) => v !== b[j]);
  if (i < 0 || !(a[i] > b[i])) throw Error('Already published or older than latest');
}
const full = 'BackpackSurvivors-' + version + '-full.nupkg';
const delta = full.replace('-full.', '-delta.');
const required = [full, 'BackpackSurvivors-win-Setup.exe', 'BackpackSurvivors-win-Portable.zip', 'RELEASES', 'releases.win.json'];
if (files.some(f => f.name === delta)) required.push(delta);
if (files.length !== required.length) throw Error('Unexpected files');
mkdirSync('packages');
for (const name of required) {
  const f = files.find(x => x.name === name);
  if (!f || !f.size) throw Error('Missing ' + name);
  let data;
  if (f.url) {
    const url = new URL(f.url);
    if (url.protocol !== 'https:' || url.hostname !== 'release-assets.githubusercontent.com') throw Error('Invalid storage host');
    for (let n = 0; n < 3 && !data; n++) {
      try {
        const r = await fetch(url,{redirect:'error',signal:AbortSignal.timeout(90000)});
        if (r.ok) data = Buffer.from(await r.arrayBuffer());
      } catch { /* Temporary links must stay out of public logs. */ }
    }
  } else data = Buffer.from(f.data, 'base64');
  if (data?.length !== f.size || 'sha256:' + createHash('sha256').update(data).digest('hex') !== f.digest)
    throw Error('Download or checksum failed for ' + name);
  writeFileSync('packages/' + name, data);
  console.log('Verified',name,data.length);
}
const feed = JSON.parse(readFileSync('packages/releases.win.json','utf8')).Assets;
const names = required.filter(n => n.endsWith('.nupkg'));
if (feed.length !== names.length) throw Error('Unexpected update feed');
for (const name of names) {
  const a = feed.find(x => x.FileName === name), f = files.find(x => x.name === name);
  if (a?.Version !== version || a.PackageId !== 'BackpackSurvivors' || a.Type !== (name === full ? 'Full' : 'Delta') ||
      a.Size !== f.size || 'sha256:' + a.SHA256.toLowerCase() !== f.digest) throw Error('Invalid update entry');
}
writeFileSync('notes.md', notes);
writeFileSync('version.txt', tag);
