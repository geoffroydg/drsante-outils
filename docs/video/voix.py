# Voix off du guide vidéo, générée EN LOCAL avec un moteur de VoiceStudio
# (https://github.com/debpalash/voicestudio) : VoxCPM2 (plus naturel et expressif
# en français que le moteur par défaut). Aucun texte n'est envoyé en ligne.
#
#   pip install "voxcpm>=2.0.3" librosa soundfile
#   python voix.py repliques.json dossier_sortie
#
# repliques.json : produit par « node fabriquer_video.js --repliques repliques.json ».
# Même voix d'un bout à l'autre : clonage de voix_reference.wav (voix de synthèse,
# créée par description) + consigne de ton (chaleureux, enthousiaste, souriant).
# Chaque réplique est contrôlée (hauteur de voix, débit) et refaite si elle dérive.
import json, os, sys, random
import numpy as np, soundfile as sf, torch, librosa
from voxcpm import VoxCPM

ICI = os.path.dirname(os.path.abspath(__file__))
REFERENCE = os.path.join(ICI, "voix_reference.wav")
TON = "(friendly and enthusiastic, dynamic and expressive delivery, smiling)"

repliques = json.load(open(sys.argv[1], encoding="utf-8"))
sortie = sys.argv[2]
os.makedirs(sortie, exist_ok=True)
torch.set_num_threads(os.cpu_count())
modele = VoxCPM.from_pretrained("openbmb/VoxCPM2", load_denoiser=False, optimize=False, device="cpu")
sr = modele.tts_model.sample_rate

def controle(w, texte):
    """Écart à la cible : voix d'homme ~120-175 Hz, débit 14-26 caractères/s, assez de voix."""
    y = librosa.resample(w.astype(np.float32), orig_sr=sr, target_sr=16000)
    f, v, _ = librosa.pyin(y, fmin=60, fmax=400, sr=16000, frame_length=1024)
    f = f[v & ~np.isnan(f)]
    if len(f) < 10: return 99
    hz, debit, voise = np.median(f), len(texte) / (len(y) / 16000), v.mean()
    return max(0, 120 - hz) / 10 + max(0, hz - 175) / 10 + max(0, 14 - debit) + max(0, debit - 26) + max(0, .45 - voise) * 20

for r in repliques:
    f = os.path.join(sortie, r["id"] + ".wav")
    if os.path.exists(f):
        continue
    meilleur = None
    for graine in (1, 2, 3, 4):
        random.seed(graine); np.random.seed(graine); torch.manual_seed(graine)
        w = modele.generate(text=TON + r["texte"], reference_wav_path=REFERENCE, cfg_value=2.0, inference_timesteps=10)
        e = controle(w, r["texte"])
        if meilleur is None or e < meilleur[0]: meilleur = (e, w, graine)
        if e == 0: break
    sf.write(f, meilleur[1], sr)
    print("ok", r["id"], "graine", meilleur[2], "écart", round(meilleur[0], 2), flush=True)
