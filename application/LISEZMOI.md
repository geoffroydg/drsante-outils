# Dr Santé Assistant (sans AutoHotkey) — version d'essai

Application Windows autonome qui fait la même chose que `scripts/DrSante.ahk`, sans AutoHotkey, et dont le comportement se règle dans un fichier : `parametrage.json`.

**Statut : à tester sur un poste.** Elle n'est pas encore installée par `Installer.ps1` ni par la version portable : l'outil AutoHotkey reste l'outil officiel tant que l'essai n'est pas validé.

## Essayer (poste du testeur)

1. Télécharger `DrSante-Assistant-test.zip` (ou, avant publication, l'artefact « DrSante-Assistant » de l'onglet Actions de GitHub).
2. Le décompresser, par exemple sur le Bureau.
3. **Quitter l'outil AutoHotkey** : clic droit sur son icône près de l'horloge → « Quitter Dr Santé outils ». (Sinon, chaque raccourci se déclencherait deux fois : l'application refuse de démarrer.)
4. Double-cliquer sur `DrSanteAssistant.exe`. Si Windows affiche « Windows a protégé votre ordinateur » : **Informations complémentaires** → **Exécuter quand même**.
5. Si Dr Santé tourne en mode administrateur : clic droit sur `DrSanteAssistant.exe` → **Exécuter en tant qu'administrateur** (sinon Windows bloque les collages).

Mêmes raccourcis que l'outil actuel, lus dans le même `config.ini` (section `[raccourcis]`) : Ctrl+clic molette = adulte, Alt+clic molette = enfant, Maj+clic molette = menu des documents, Ctrl+Alt+V = vider le dossier patient.

Icône près de l'horloge (clic droit) : copier le prompt Heidi, voir les raccourcis actifs, inspecter la fenêtre Dr Santé, ouvrir le dossier des réglages, recharger le paramétrage, quitter.

## Ce qui est identique à l'outil AutoHotkey

- Mêmes balises Heidi, mêmes séquences de collage (29 tabulations, 5 tabulations des ordonnances…), même texte final collé (macros d'identité, antécédents, traitements, gras retiré, `{{Macro}}` corrigé).
- Mêmes garde-fous (`docs/securite.md`) : collage arrêté si Dr Santé n'est plus au premier plan ; presse-papiers exclu de l'historique Win+V et du cloud ; clavier et souris bloqués pendant le collage (mode administrateur) puis toujours débloqués ; dossier patient vidé seulement s'il porte le marqueur `.dossier_patient_drsante` et n'est pas un dossier sensible ; P-touch Editor accepté seulement dans Program Files ; étiquettes temporaires supprimées après 12 h ; presse-papiers vidé avec le dossier patient.
- Alerte si un élément obligatoire manque (`[À COMPLÉTER : …]`, ITT, heure de l'examen, constatations).
- Nom du programme Dr Santé (`DrSanteDesktop.exe`) figé dans le code : un réglage ne peut pas envoyer les collages vers une autre fenêtre.

## Ce qui est nouveau

- **Plus d'AutoHotkey** : un seul `.exe` (compilé par GitHub avec le compilateur fourni par Windows, .NET Framework 4.8 présent sur tous les Windows 10/11).
- **Paramétrable sans programmer** : `parametrage.json` décrit les raccourcis par défaut, les scénarios de consultation (étapes), les documents reconnus (balise, type, libellé du menu) et les macros Dr Santé.
- **Paramétrage par poste** : copier `parametrage.json` dans le dossier des réglages (`%APPDATA%\DrSanteOutils\`, ou `reglages\` en portable ; menu « Ouvrir le dossier des réglages ») et le modifier. Ce fichier remplace celui fourni ; s'il contient une erreur, un message l'indique et celui fourni est utilisé.
- **Inspecteur Dr Santé** (accessibilité Windows, sans toucher à Dr Santé) : liste les champs de la fenêtre et marque celui qui a le curseur, dans `inspection_drsante.txt`. Aucune donnée patient : seuls les libellés de boutons et d'onglets sont notés, jamais le contenu des champs. Sert à remplacer les « 29 × Tab » par l'étape `{ "champ": "<identifiant>" }`, insensible à la disposition des champs (point 3 de `docs/points_a_verifier.md`).

## Format de `parametrage.json`

Étapes possibles (dans `scenarios.*.etapes`, `etapes_ordonnance`, `etapes_texte` ou `documents[].etapes`) :

| Étape | Effet |
|---|---|
| `{ "coller": "ANAMNESE" }` | colle le champ `[ANAMNESE]` de la synthèse (vide : rien) |
| `{ "coller": "$texte" }` / `"$titre"` / `"$sous_categorie"` | colle le texte, le titre ou la sous-catégorie du document choisi |
| `{ "touche": "Tab", "fois": 29, "pause": 35 }` | appuie 29 fois sur Tab, 35 ms entre chaque (`Entree`, `Echap`, `Haut`, `F2`, `Ctrl+A`…) |
| `{ "pause": 200 }` | attend 200 ms |
| `{ "justifier": true }` | Ctrl+A, Ctrl+J, Ctrl+Fin (si le document est « justifier » et `justifier=1` sur le poste) |
| `{ "champ": "IdentifiantDuChamp" }` | place le curseur dans un champ précis (identifiant lu par l'inspecteur) |

Documents : `type` = `courrier`, `ordonnance`, `certificat`, `imagerie` ou `texte`. **Nouvelle balise = une ligne dans `documents`** (et la même balise dans le prompt Heidi), sans recompiler.

Raccourcis : syntaxe AutoHotkey (`^MButton`) ou lisible (`Ctrl+Clic molette`, `Ctrl+Alt+V`, `Maj+F2`, `Win+Bouton latéral 1`). Actions : `scenario:<nom>`, `menu_documents`, `vider_dossier_patient`, `copier_prompt`.

## Code

- `src/Extraction.cs` : lecture des balises (portage fidèle de DrSante.ahk), code pur testé.
- `src/Parametrage.cs` : `parametrage.json` et `config.ini`.
- `src/Touches.cs` : noms de touches et raccourcis.
- `src/Crochets.cs` : raccourcis globaux (clavier et boutons de souris).
- `src/Clavier.cs` : envoi des touches, presse-papiers privé, fenêtre active.
- `src/Programme.cs` : icône, menu des documents, scénarios.
- `src/Outils.cs` : étiquette b-PAC, vidage du dossier patient.
- `src/Inspecteur.cs` : inspection et ciblage des champs (UI Automation).
- `tests/Tests.cs` : 48 tests sur une synthèse fictive.

Compilation et tests : `.github/workflows/application.yml` (à chaque modification du dossier `application/`).

## Et morluto/rea ?

[rea](https://github.com/morluto/rea) est une boîte à outils d'**analyse** de logiciels pour agents IA (rétro-ingénierie), pas une base pour construire une application. Il a été installé et évalué (`npx rea-agents`, v7.1.0). Son usage possible ici : analyser l'installation de Dr Santé pour connaître ses champs (par exemple si c'est une application .NET/WPF). L'**inspecteur** intégré obtient l'essentiel de cette information par l'accessibilité Windows, sans décompiler Dr Santé (logiciel sous licence) : c'est la voie retenue. rea reste une option, à n'utiliser qu'après avoir vérifié que la licence de Dr Santé le permet.
