# Voix off du guide vidéo, générée EN LOCAL avec VoiceStudio (moteur OmniVoice,
# https://github.com/debpalash/voicestudio). Aucun texte n'est envoyé en ligne.
#
#   PYTHONPATH=<clone voicestudio> python voix.py repliques.json dossier_sortie [voix_reference.wav]
#
# repliques.json : [{"id": "s01_0", "texte": "..."}...] (produit par fabriquer_video.js --repliques).
# Sans voix de référence : la première réplique est créée par « voice design »
# (voix d'homme, français), puis sert de référence (clonage) à toutes les autres,
# pour garder la même voix d'un bout à l'autre.
import json, os, sys, random
import numpy as np
import torch
from omnivoice.models.omnivoice import OmniVoice
from omnivoice.utils.audio import save_audio

repliques = json.load(open(sys.argv[1], encoding="utf-8"))
sortie = sys.argv[2]
ref = sys.argv[3] if len(sys.argv) > 3 else None
os.makedirs(sortie, exist_ok=True)
torch.set_num_threads(os.cpu_count())

modele = OmniVoice.from_pretrained("k2-fsa/OmniVoice", device_map="cpu", dtype=torch.float32,
                                   allow_tokenizer_fallback=True)

def graine(n=1234):
    random.seed(n); np.random.seed(n); torch.manual_seed(n)

ref_texte = None
if ref is None:
    graine()
    texte = "Bonjour, je vous présente Dr Santé outils, de la dictée Heidi au dossier Dr Santé."
    a = modele.generate(text=texte, language="fr", instruct="male, middle-aged, moderate pitch")
    ref = os.path.join(sortie, "_reference.wav")
    save_audio(ref, a[0], modele.sampling_rate)
    ref_texte = texte

for r in repliques:
    f = os.path.join(sortie, r["id"] + ".wav")
    if os.path.exists(f):
        continue
    graine()
    a = modele.generate(text=r["texte"], language="fr", ref_audio=ref, ref_text=ref_texte)
    save_audio(f, a[0], modele.sampling_rate)
    print("ok", r["id"], flush=True)
