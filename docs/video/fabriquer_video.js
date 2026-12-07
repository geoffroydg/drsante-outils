// Fabrique la vidéo animée à partir de animation.html (Node + Playwright + ffmpeg).
//   node fabriquer_video.js --repliques repliques.json        texte de la voix off (pour voix.py)
//   node fabriquer_video.js --apercu 12.5 20 [--voix dossier]  captures PNG à ces instants
//   node fabriquer_video.js sortie.mp4 [--voix dossier] [--musique fichier.wav] [--fps 30]
// --voix : dossier des répliques WAV (voix.py) ; le minutage s'adapte à leur durée.
// Produit aussi les sous-titres .srt à côté de la vidéo.
const { chromium } = require('playwright');
const { spawn, execFileSync } = require('child_process');
const fs = require('fs');
const path = require('path');

const args = process.argv.slice(2);
const opt = (nom, def) => { const i = args.indexOf(nom); return i >= 0 ? args.splice(i, 2)[1] : def; };
const voix = opt('--voix'), musique = opt('--musique'), fps = +opt('--fps', 30), repl = opt('--repliques');
const duree = f => +execFileSync('ffprobe', ['-v', 'error', '-show_entries', 'format=duration', '-of', 'csv=p=0', f]).toString();

(async () => {
  const page = await (await chromium.launch()).newPage({ viewport: { width: 1920, height: 1080 } });
  await page.goto('file://' + path.join(__dirname, 'animation.html') + '?capture');
  await page.evaluate(() => document.fonts.ready);

  if (repl) {
    fs.writeFileSync(repl, JSON.stringify(await page.evaluate(() => repliques()), null, 1));
    process.exit(0);
  }
  if (voix) {
    const d = {};
    for (const f of fs.readdirSync(voix)) if (/^s\d\d_\d+\.wav$/.test(f)) d[f.slice(0, -4)] = duree(path.join(voix, f));
    await page.evaluate(d => appliquerVoix(d), d);
  }
  const total = await page.evaluate(() => window.DUREE);

  if (args[0] === '--apercu') {
    for (const t of args.slice(1)) { await page.evaluate(t => render(t), +t); await page.screenshot({ path: `apercu_${t}.png` }); }
    process.exit(0);
  }

  const sortie = args[0] || 'DrSante-outils-guide.mp4';
  const srt = (await page.evaluate(() => sousTitres())).map((s, i) => {
    const f = x => new Date(x * 1000).toISOString().substr(11, 12).replace('.', ',');
    return `${i + 1}\n${f(s.debut)} --> ${f(s.fin)}\n${s.texte}\n`;
  }).join('\n');
  fs.writeFileSync(sortie.replace(/\.mp4$/, '.srt'), srt);

  // 1) Piste son : répliques placées à leur instant + musique baissée sous la voix
  const son = sortie.replace(/\.mp4$/, '.son.wav');
  const entrees = [], filtres = [];
  if (voix) {
    const r = (await page.evaluate(() => repliques())).filter(x => fs.existsSync(path.join(voix, x.id + '.wav')));
    r.forEach((x, i) => { entrees.push('-i', path.join(voix, x.id + '.wav'));
      filtres.push(`[${i}:a]aresample=48000,aformat=channel_layouts=stereo,adelay=${Math.round((x.debut + .15) * 1000)}:all=1[v${i}]`); });
    filtres.push(`${r.map((_, i) => `[v${i}]`).join('')}amix=inputs=${r.length}:normalize=0,apad=whole_dur=${total}[voix]`);
  } else filtres.push(`anullsrc=r=48000:cl=stereo,atrim=0:${total}[voix]`);
  if (musique) {
    const m = entrees.length / 2;
    entrees.push('-i', musique);
    filtres.push(`[voix]asplit[vx][vc]`, `[${m}:a]volume=0.22,atrim=0:${total}[mu]`,
      `[mu][vc]sidechaincompress=threshold=0.015:ratio=8:attack=40:release=700[mub]`,
      `[vx][mub]amix=inputs=2:normalize=0,loudnorm=I=-16:TP=-1.5[out]`);
  } else filtres.push(`[voix]anull[out]`);
  execFileSync('ffmpeg', ['-y', '-loglevel', 'error', ...entrees, '-filter_complex', filtres.join(';'), '-map', '[out]', '-t', String(total), '-ar', '48000', son]);

  // 2) Images, puis assemblage avec le son
  const ff = spawn('ffmpeg', ['-y', '-loglevel', 'error', '-f', 'image2pipe', '-framerate', String(fps), '-i', '-', '-i', son,
    '-c:v', 'libx264', '-preset', 'medium', '-crf', '20', '-pix_fmt', 'yuv420p', '-movflags', '+faststart',
    '-c:a', 'aac', '-b:a', '160k', '-shortest', sortie], { stdio: ['pipe', 'inherit', 'inherit'] });
  const n = Math.round(total * fps);
  for (let i = 0; i < n; i++) {
    await page.evaluate(t => render(t), i / fps);
    const img = await page.screenshot({ type: 'jpeg', quality: 92 });
    if (!ff.stdin.write(img)) await new Promise(r => ff.stdin.once('drain', r));
    if (i % (fps * 20) === 0) console.log(`${Math.round(i / fps)} s / ${Math.round(total)} s`);
  }
  ff.stdin.end();
  ff.on('close', c => { fs.rmSync(son, { force: true }); console.log(c === 0 ? 'Vidéo : ' + sortie : 'Erreur ffmpeg ' + c); process.exit(c); });
})();
