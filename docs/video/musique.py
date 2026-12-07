# Fond musical doux et rythmé, entièrement synthétisé (aucun morceau protégé) :
# nappe d'accords, arpège léger à 120/min, basse souple, avec écho. Sortie WAV stéréo 48 kHz.
#   python musique.py duree_en_secondes sortie.wav
import sys, wave
import numpy as np

duree = float(sys.argv[1]); sortie = sys.argv[2]
sr = 48000
n = int(duree * sr) + sr
t = np.arange(n) / sr
f = lambda m: 440 * 2 ** ((m - 69) / 12)

# Progression apaisante (do majeur 7, la mineur 7, fa majeur 7, sol 6), 8 s par accord
accords = [[48, 55, 64, 71], [45, 52, 60, 67], [41, 48, 57, 64], [43, 50, 59, 64]]
mes = 8.0
g = np.zeros((n, 2))

def note(m, debut, long, vol, pan, attaque=1.5, brillance=1):
    i0 = int(debut * sr); i1 = min(n, i0 + int(long * sr))
    if i0 >= n: return
    tt = np.arange(i1 - i0) / sr
    env = np.minimum(1, tt / attaque) * np.exp(-tt / (long * .55))
    x = sum(np.sin(2 * np.pi * f(m) * k * tt) / k ** 2.2 for k in range(1, 2 + brillance)) * env * vol
    g[i0:i1, 0] += x * (1 - pan); g[i0:i1, 1] += x * pan

k = 0
while k * mes < duree + mes:
    a = accords[k % 4]
    for j, m in enumerate(a):                       # nappe douce
        note(m, k * mes, mes * 1.2, .04, .3 + .13 * j, attaque=2.0, brillance=2)
    motif = [0, 2, 1, 3, 2, 1, 3, 2]
    for j in range(16):                             # arpège léger, une note par demi-temps (120/min)
        m = a[motif[j % 8]] + 12 + (12 if j % 8 == 3 else 0)
        note(m, k * mes + j * .5, 1.6, .028 if j % 2 else .036, .5 + .3 * np.sin(j * .7), attaque=.008, brillance=3)
    for j in range(4):                              # basse souple sur chaque temps fort
        note(a[0] - 12, k * mes + j * 2, 1.8, .07, .5, attaque=.02, brillance=1)
    k += 1

# Écho / espace
for d, v in [(.37, .35), (.71, .22), (1.13, .12)]:
    s = int(d * sr); g[s:] += g[:-s][:, ::-1] * v
# Fondu d'entrée et de sortie
fe = np.minimum(1, t / 3) * np.minimum(1, np.maximum(0, (duree - t) / 5))
g *= fe[:, None]
g /= np.abs(g).max() + 1e-9
g = (g[:int(duree * sr)] * .8 * 32767).astype(np.int16)
with wave.open(sortie, 'wb') as w:
    w.setnchannels(2); w.setsampwidth(2); w.setframerate(sr); w.writeframes(g.tobytes())
