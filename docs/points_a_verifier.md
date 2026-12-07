# Points à vérifier

1. **Prompt Heidi / drapeaux rouges** : RÉGLÉ — le prompt contient bien `<u>**texte**</u>` et le soulignement s'affiche dans Heidi (vérifié par le médecin). Prompt allégé de 91 000 à 57 000 caractères (règles communes regroupées en tête : balises, macros, éléments obligatoires).
2. **Certificat d'inaptitude** : CORRIGÉ — décret n° 88-977 du 11 octobre 1988 (vérifié : arrêté du 13 septembre 1989 et tableau CNOM 04/2025). Il ne concerne que l'EPS : retiré du certificat de contre-indication au sport en club.
3. **Postes de confrères** : les raccourcis AHK dépendent de la disposition des champs de Dr Santé (nombre de tabulations). À tester sur chaque poste.
4. **Étiquettes** : nécessitent P-touch Editor + SDK b-PAC sur le poste. Modèle `.lbx` fourni (`modeles/etiquette/`, auteur retiré des métadonnées) et utilisé par défaut.
5. **Certificats** : vérifier que Heidi recopie bien `{NomPrenomPatient}` et `{DateNaissancePatient}` sans les modifier, et que Dr Santé les remplace dans un document de type certificat.
6. **NB du certificat sport** : SUPPRIMÉ à la demande du médecin (contredisait le CNOM : chaque fédération fixe le contenu des examens du CACI).
7. **Nom du médecin** : `{AuteurNomLong}` affiche « Docteur NOM Prénom » (vérifié par le médecin) : pas de « Dr » à ajouter. Heidi double parfois les accolades (`{{…}}`) : corrigé automatiquement au collage.
8. **Conversion PDF du dossier patient** (`scripts/Convertir_en_pdf.ps1`, non testée sur Windows) : après extraction, chaque document non PDF garde son original et reçoit « nom (ext).pdf ». Images/texte/HTML via Edge invisible (réseau coupé), Word/Excel/PowerPoint via Office (sinon LibreOffice). Vérifier : PDF créés, pas de fenêtre Word qui apparaît, rien de déposé après Ctrl+Alt+V. Le journal `journal_aplatissement.txt` indique les types de fichiers reçus (extensions seulement).
