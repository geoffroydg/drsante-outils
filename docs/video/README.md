# Guide vidéo animé

Vidéo de présentation de Dr Santé outils pour les confrères (≈ 4 min, 1920 × 1080, voix off, musique douce, sous-titres).
Réalisée par le Dr Geoffroy Dagher (prononcer « Daguerre »).

- `animation.html` : l'animation (ouvrir dans un navigateur = aperçu en direct, muet).
- `voix.py` : voix off générée **en local** avec [VoiceStudio](https://github.com/debpalash/voicestudio) (moteur VoxCPM2, voix de référence `voix_reference.wav`, consigne de ton, contrôle automatique de chaque réplique) ; aucun texte envoyé en ligne. Prononciation adaptée automatiquement (« Dagher » → « Daguerre », « Ctrl » → « Contrôle »).
- `musique.py` : fond musical doux, synthétisé (libre de droits), baissé automatiquement quand la voix parle.
- `fabriquer_video.js` : assemble images, voix et musique en MP4 + sous-titres `.srt`. Le minutage de chaque scène s'adapte à la durée de la voix.

```bash
node fabriquer_video.js --repliques repliques.json
PYTHONPATH=<clone voicestudio> python voix.py repliques.json voix/   # VoxCPM2 (pip install "voxcpm>=2.0.3" librosa)
python musique.py 300 musique.wav
node fabriquer_video.js DrSante-outils-guide.mp4 --voix voix --musique musique.wav
```

Exemples **entièrement fictifs** (aucune donnée patient). Pour modifier un texte : sous-titres dans `caps` de chaque scène de `animation.html`, puis supprimer le WAV de la réplique concernée et relancer `voix.py` (seules les répliques manquantes sont refaites).

## Remplacer par votre propre voix (facultatif)

La voix fournie est synthétique. Pour la vôtre : lire le texte ci-dessous en suivant la vidéo (un sous-titre = une phrase), puis l'ajouter dans un logiciel de montage (Clipchamp, fourni avec Windows).

1. Dr Santé outils : de la dictée Heidi au dossier Dr Santé. Un guide du Dr Geoffroy Dagher (« Daguerre »), pour l'installer et l'utiliser.
2. Pendant la consultation, Heidi écoute et transcrit. Elle rédige une synthèse structurée, avec notre prompt commun. Un raccourci souris la colle au bon endroit dans Dr Santé. Règle d'or : rien n'est inventé.
3. Il vous faut un PC Windows avec Dr Santé, un compte Heidi, une souris à molette cliquable. En option, une imprimante Brother pour les étiquettes du carnet de santé.
4. Téléchargez le programme d'installation et double-cliquez dessus. Si Windows affiche un avertissement : « Informations complémentaires », puis « Exécuter quand même ».
5. Le dossier patient doit être un dossier nouveau ou vide, hors OneDrive : il est vidé chaque soir. Gardez le lancement au démarrage en mode administrateur, puis Installer, puis Oui.
6. Dans Dr Santé outils : « Copier le prompt Heidi ». Dans Heidi, créez un nouveau modèle, collez le prompt dans la partie « Structure », enregistrez. Pastille verte : prêt.
7. En consultation, lancez Heidi. À la fin, copiez la note complète. Dans Dr Santé, cliquez dans le champ Anamnèse, puis Ctrl + clic molette (adulte) ou Alt + clic molette (enfant). Ne touchez à rien pendant le collage.
8. Pour les courriers et certificats : document vide dans Dr Santé, clic dedans, Maj + clic molette, choisir dans le menu.
9. Pour les ordonnances et examens complémentaires (imagerie, kiné, infirmier…) : nouvel examen complémentaire, clic dans le champ « Sous-catégorie » (indispensable, sinon le collage se décale), Maj + clic molette, choisir l'ordonnance.
10. En fin de consultation : Ctrl+Alt+V vide le dossier patient et le presse-papiers.
11. Les raccourcis se changent dans Dr Santé outils, « Modifier les raccourcis ».
12. Les mises à jour sont automatiques. Si le prompt change, recopiez-le. Conseil : désactivez l'historique du presse-papiers de Windows.
13. Remplaçants : version clé USB, DrSante.exe, icône près de l'horloge.
14. En cas de message d'erreur : recopier la note complète de Heidi, ou revenir dans Dr Santé et relancer. Toujours relire avant de valider.
