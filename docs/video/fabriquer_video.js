// Fabrique la vidéo animée à partir de animation.html (Node + Playwright + ffmpeg).
//   node fabriquer_video.js [sortie.mp4] [images/s]
//   node fabriquer_video.js --apercu 12.5 20   (captures PNG à ces instants)
// Produit aussi le fichier de sous-titres .srt à côté de la vidéo.
const { chromium } = require('playwright');
const { spawn } = require('child_process');
const fs = require('fs');
const path = require('path');

(async () => {
  const args = process.argv.slice(2);
  const page = await (await chromium.launch()).newPage({ viewport: { width: 1920, height: 1080 } });
  await page.goto('file://' + path.join(__dirname, 'animation.html') + '?capture');
  await page.evaluate(() => document.fonts.ready);
  const duree = await page.evaluate(() => window.DUREE);

  if (args[0] === '--apercu') {
    for (const t of args.slice(1)) {
      await page.evaluate(t => render(t), +t);
      await page.screenshot({ path: `apercu_${t}.png` });
    }
    process.exit(0);
  }

  const sortie = args[0] || 'DrSante-outils-guide.mp4';
  const fps = +(args[1] || 30);
  const srt = (await page.evaluate(() => sousTitres())).map((s, i) => {
    const f = x => new Date(x * 1000).toISOString().substr(11, 12).replace('.', ',');
    return `${i + 1}\n${f(s.debut)} --> ${f(s.fin)}\n${s.texte}\n`;
  }).join('\n');
  fs.writeFileSync(sortie.replace(/\.mp4$/, '.srt'), srt);

  const ff = spawn('ffmpeg', ['-y', '-loglevel', 'error', '-f', 'image2pipe', '-framerate', String(fps), '-i', '-',
    '-f', 'lavfi', '-i', 'anullsrc=r=48000:cl=stereo',   // piste son muette (meilleure compatibilité lecteurs / WhatsApp)
    '-c:v', 'libx264', '-preset', 'medium', '-crf', '20', '-pix_fmt', 'yuv420p', '-movflags', '+faststart',
    '-c:a', 'aac', '-shortest', sortie], { stdio: ['pipe', 'inherit', 'inherit'] });

  const n = Math.round(duree * fps);
  for (let i = 0; i < n; i++) {
    await page.evaluate(t => render(t), i / fps);
    const img = await page.screenshot({ type: 'jpeg', quality: 92 });
    if (!ff.stdin.write(img)) await new Promise(r => ff.stdin.once('drain', r));
    if (i % (fps * 10) === 0) console.log(`${Math.round(i / fps)} s / ${Math.round(duree)} s`);
  }
  ff.stdin.end();
  ff.on('close', c => { console.log(c === 0 ? 'Vidéo : ' + sortie : 'Erreur ffmpeg ' + c); process.exit(c); });
})();
